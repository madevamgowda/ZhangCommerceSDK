# Employee Purchase Quota Management — Training Use Case Overview

## Who This Is For

D365 Finance & Operations developers who are new to D365 Commerce and want to understand how the Commerce extension layers relate to each other. You already know X++, tables, forms, and data entities. This use case shows you how those concepts map to Commerce SDK equivalents.

---

## Business Scenario

A retail chain gives store employees a **20% staff discount** on merchandise purchases, but enforces a **$500 monthly quota** per employee. The system must:

- Validate the employee's remaining quota in real time when the cashier initiates an employee purchase
- Apply the discount automatically if quota is available
- Present a **Manager Override** option if the quota is exhausted
- Work in **offline mode** (store disconnected from HQ) using a cached copy of quota data
- Write the deduction back to HQ after checkout via real-time service
- Keep the channel DB cache in sync with HQ via CDX (Commerce Data Exchange)

---

## Why This Use Case Is Unique

This scenario is **not covered** by any Microsoft-published Commerce SDK sample. It is unique because it combines:

| Feature | What Makes It Non-Standard |
|---|---|
| RTS read + write in one flow | Most samples only read from HQ; this writes back after checkout |
| Offline CDX fallback for a business rule | Most offline samples just show read-only data |
| Manager override with client-side dialog | No published sample chains quota check → override → discount |
| Post-checkout CRT trigger | Rarely demonstrated as a quota/business rule enforcement point |

---

## Architecture Layers

```
┌─────────────────────────────────────────────────────────────────┐
│  D365 HQ (X++)                                                  │
│  ┌─────────────────────────────────────────────────────────┐   │
│  │ GHZRetailEmployeeQuota table                             │   │
│  │ GHZRetailTransactionServiceEx_Extension class            │   │
│  │   • ghzGetEmployeeQuotaInfo()   — RTS read method        │   │
│  │   • ghzUpdateEmployeeQuotaUsage() — RTS write method     │   │
│  │ CDX job GHZ7500 → pushes quota data to channel DB        │   │
│  └─────────────────────────────────────────────────────────┘   │
└───────────────────────────────┬─────────────────────────────────┘
                                │ Real-Time Service (HTTPS)
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  CRT / Scale Unit (C# .NET Standard 2.0)                        │
│  ┌─────────────────────────────────────────────────────────┐   │
│  │ GetEmployeeQuotaDataService  — reads quota              │   │
│  │   Online  → InvokeExtensionMethodRealtimeRequest (RTS)  │   │
│  │   Offline → DatabaseContext query on channel DB view     │   │
│  │ UpdateEmployeeQuotaDataService — deducts quota          │   │
│  │   Online  → RTS write to HQ                             │   │
│  │   Offline → stored proc on channel DB                   │   │
│  │ CheckoutCartQuotaUpdateTrigger — post-checkout hook      │   │
│  │ EmployeeQuotaController — REST endpoint for POS         │   │
│  └─────────────────────────────────────────────────────────┘   │
└───────────────────────────────┬─────────────────────────────────┘
                                │ REST / DatabaseContext
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  Channel Database (SQL Server)                                   │
│  ┌─────────────────────────────────────────────────────────┐   │
│  │ ext.GHZRETAILEMPLOYEEQUOTACACHE  — quota cache table     │   │
│  │ ext.GHZEMPLOYEEQUOTACACHEVIEW    — CRT reads from here   │   │
│  │ ext.GHZUPDATEEMPLOYEEQUOTACACHE  — offline write proc    │   │
│  └─────────────────────────────────────────────────────────┘   │
└───────────────────────────────┬─────────────────────────────────┘
                                │ CDX Download (GHZ7500)
┌─────────────────────────────────────────────────────────────────┐
│  POS / Store Commerce (TypeScript)                               │
│  ┌─────────────────────────────────────────────────────────┐   │
│  │ Operation 60010: Employee Purchase button               │   │
│  │ EmployeeIdInputDialog — alphanumeric numpad input       │   │
│  │ QuotaExceededDialog   — manager override confirmation   │   │
│  │ PostCartCheckoutQuotaDeductTrigger — cashier message    │   │
│  └─────────────────────────────────────────────────────────┘   │
└─────────────────────────────────────────────────────────────────┘
```

---

## Data Flow: Online Purchase

```
Cashier presses "Employee Purchase" button (Op 60010)
    │
    ▼
EmployeeIdInputDialog → cashier enters "000160"
    │
    ▼
EmployeePurchaseOperationRequestHandler
    │
    ├─ Calls CRT controller: POST /Commerce/EmployeeQuota/GetEmployeeQuotaInfo
    │       │
    │       └─ GetEmployeeQuotaDataService.Execute()
    │               │
    │               └─ InvokeExtensionMethodRealtimeRequest("ghzGetEmployeeQuotaInfo")
    │                       │
    │                       └─ X++ GHZRetailTransactionServiceEx_Extension.ghzGetEmployeeQuotaInfo()
    │                           reads GHZRetailEmployeeQuota table
    │                           returns container [true, '', jsonArray]
    │
    ├─ IF quota remaining > 0:
    │       SaveExtensionPropertiesOnCartClientRequest (GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID)
    │       TotalDiscountPercentOperationRequest (20%)
    │       ShowMessageDialogClientRequest ("Discount applied, $X remaining")
    │
    └─ IF quota = 0:
            QuotaExceededDialog → manager presses "Override" or cashier presses "Cancel"

Cashier completes checkout (Checkout button)
    │
    ▼
CRT CheckoutCartRequest executes
    │
    └─ CheckoutCartQuotaUpdateTrigger.OnExecuted()
            reads GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID from SalesOrder.ExtensionProperties
            Calls UpdateEmployeeQuotaDataService
                └─ InvokeExtensionMethodRealtimeRequest("ghzUpdateEmployeeQuotaUsage")
                    X++ updates GHZRetailEmployeeQuota.UsedAmount
```

---

## Data Flow: Offline Purchase

```
Store loses connectivity to CSU / HQ
    │
GetEmployeeQuotaDataService catches FeatureNotSupportedException
    │
    └─ Queries ext.GHZEMPLOYEEQUOTACACHEVIEW via DatabaseContext
       (last synced value — may be up to 24h old)
       Sets IsOfflineCache = true on returned entity
       POS shows "[Offline cache]" warning to cashier

Checkout completes offline
    │
UpdateEmployeeQuotaDataService catches FeatureNotSupportedException
    │
    └─ Calls ext.GHZUPDATEEMPLOYEEQUOTACACHE stored proc
       Updates channel DB cache locally

Store comes back online
    │
    ├─ P-job uploads offline transactions to HQ
    │       HQ processes normal sales — quota updates come from RTS on next purchase
    │
    └─ CDX job GHZ7500 runs (nightly or manual)
            Pushes HQ-authoritative GHZRetailEmployeeQuota rows to channel DB
            Overwrites locally-modified USEDAMOUNT with HQ value
```

---

## F&O Concept Mapping Table

| F&O Concept | Commerce Equivalent | Location |
|---|---|---|
| AIF Service class | RetailTransactionServiceEx extension | HQ X++ |
| AIF method return type | `container` (index-based) | HQ X++ |
| CDX / DIXF | CDX job + subjob seed data XML | HQ X++ resource |
| Data entity | `CommerceEntity` with `[Column]` attributes | CRT C# |
| Service class / Business logic | `IRequestHandlerAsync` handler | CRT C# |
| Table buffer | `DatabaseContext` + `SqlPagedQuery` | CRT C# |
| Service trigger / override | `IRequestTriggerAsync` | CRT C# |
| Form datasource method | `IController` REST endpoint | CRT C# |
| Form control | TypeScript dialog + `controlFactory.create` | POS TypeScript |
| Info action / button | POS operation (manifest.json) | POS TypeScript |
| Global variable passing | Cart extension property | POS TypeScript |

---

## Learning Path (Recommended Order)

| Day | Module | Focus |
|---|---|---|
| 1 | `01_HQ_Layer_Exercises.md` | X++ table, RTS class, CDX seed data |
| 2 | `02_ChannelDatabase_Layer_Exercises.md` | SQL schema, views, stored procs, grants |
| 3 | `03_CRT_Layer_Exercises.md` | CommerceEntity, handlers, triggers, offline fallback |
| 4 | `04_POS_Layer_Exercises.md` | TypeScript operations, dialogs, extension properties |
| 5 | `05_EndToEnd_Verification.md` | Deploy and test all four layers together |

---

## Folder Structure

```
EmployeeQuotaManagement/
├── HQ/                          X++ model (deploy to AOS)
│   └── GHZEmployeeQuota/
│       └── GHZEmployeeQuota/
│           ├── AxTable/         GHZRetailEmployeeQuota.xml
│           ├── AxClass/         RTS extension + DataContract + CDX handler
│           └── AxResource/      CDX seed data XML
├── ChannelDatabase/             SQL scripts (run by installer)
│   └── Scripts/
│       ├── 001_CreateEmployeeQuotaCache.sql
│       └── 002_CreateViewsAndStoredProcs.sql
├── CommerceRuntime/             C# CRT handlers (netstandard2.0)
│   ├── Entities/                EmployeeQuotaInfo.cs
│   ├── Messages/                Request/Response pairs
│   ├── RequestHandlers/         Get + Update handlers
│   ├── Triggers/                CheckoutCartQuotaUpdateTrigger.cs
│   └── Controllers/             EmployeeQuotaController.cs
├── Pos/                         TypeScript POS extension
│   ├── Operations/              EmployeePurchase operation (ID: 60010)
│   ├── Dialogs/                 EmployeeIdInputDialog + QuotaExceededDialog
│   └── Triggers/                PostCartCheckoutQuotaDeductTrigger.ts
├── ScaleUnit/                   Packaging project (references CRT + DB + POS)
└── TrainingGuide/               This documentation
```
