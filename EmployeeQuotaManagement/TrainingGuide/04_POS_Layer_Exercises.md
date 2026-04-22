# Module 4: POS Layer (TypeScript)

## Prerequisites
- Node.js 14+ and npm/yarn installed
- Visual Studio Code (recommended for TypeScript)
- Module 3 complete (ScaleUnit deployed and accessible)
- Store Commerce App installed and configured against your CSU

---

## Key Concepts (Read Before Exercises)

### 1. The Operation Trinity
Every custom POS operation requires exactly four files plus a manifest entry:

| File | Purpose | F&O Equivalent |
|---|---|---|
| `OperationRequest.ts` | Data contract with operation ID | AIF inbound port |
| `OperationResponse.ts` | Return type | AIF outbound port |
| `OperationRequestFactory.ts` | Creates request from button context | SysOperation framework binder |
| `OperationRequestHandler.ts` | Executes business logic | Service class method |
| `manifest.json` entry | Registers all four with POS | AIF service registration |

Missing any one file, or having the operation ID mismatch between the request and manifest.json, causes the button to silently do nothing.

### 2. `controlFactory.create()` — The Only Way to Get a NumPad
```typescript
// CORRECT
this._numPad = this.context.controlFactory.create(
    correlationId,
    "AlphanumericNumPad",
    options,
    containerElement
);

// WRONG — never create raw HTML inputs in POS dialogs
// document.createElement("input") // breaks scanner integration, accessibility, theming
```
The `controlFactory` wires up the POS input broker, which handles barcode scanners, MSR (magnetic stripe reader), and keyboard remapping. Creating a raw HTML input bypasses all of this.

### 3. Cart Extension Properties — The Right Way to Pass Context
```typescript
// Tag the cart with employee ID — CRT trigger reads this after checkout
let extProp = new ProxyEntities.CommercePropertyClass();
extProp.Key = "GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID";
extProp.Value = new ProxyEntities.CommercePropertyValueClass();
extProp.Value.StringValue = employeeId;

await this.context.runtime.executeAsync(
    new SaveExtensionPropertiesOnCartClientRequest([extProp], correlationId)
);
```
Extension properties persist on the cart through checkout and appear on the `SalesOrder.ExtensionProperties` in CRT. This is the correct, version-safe way to pass context from POS to CRT — not global variables or session storage.

### 4. `TotalDiscountPercentOperationRequest` — What It Actually Does
This applies a **manual total discount** to the cart. It is equivalent to the cashier typing a percentage in the "Discount %" field on the POS cart. It is NOT connected to the D365 pricing engine or trade agreements. The discount appears as a discount line on the transaction and is visible on the receipt.

### 5. POS Trigger vs CRT Trigger — Who Does What
| Concern | POS Trigger | CRT Trigger |
|---|---|---|
| User feedback (messages) | Yes | No |
| Business logic | No | Yes |
| Database writes | No (client-side only) | Yes |
| Survives app close? | No | Yes |
| Fires in offline mode? | Yes | Yes |

Rule: **Business logic always goes in CRT. POS triggers are for UI only.**

---

## Exercises

### Exercise 4.1 — Register the Operation in POS Button Grid (Guided)

After deploying the extension package to Store Commerce:

1. In HQ, navigate to `Retail and Commerce > Channel setup > POS > Button grids`
2. Open your test store's button grid
3. Add a new button:
   - **Action**: `Run extension operation`
   - **Operation ID**: `60010`
   - **Text**: `Employee Purchase`
4. Save and run CDX job `1090` (Registers) to push the button grid config to the store
5. In Store Commerce, navigate to the transaction screen — verify the button appears
6. Press the button — verify the `EmployeeIdInputDialog` opens with an alphanumeric numpad

**Troubleshooting:** If the button appears but nothing happens when pressed:
- Open Store Commerce Developer Tools (`F12`)
- Check the Console tab for JavaScript errors
- Check that the operation ID in `manifest.json` matches the ID in `EmployeePurchaseOperationRequest.ts`

---

### Exercise 4.2 — Test the Happy Path (Guided)

With a test employee (ID: `000160`) having a $100 quota and $0 used:

1. Add any product to the cart
2. Press the **Employee Purchase** button
3. Enter `000160` in the alphanumeric numpad, press Confirm
4. Verify:
   - The 20% discount is applied as a discount line on the cart
   - A confirmation message appears: "20% staff discount applied. Remaining quota: $100.00"
5. Complete checkout
6. Verify in HQ that `GHZRetailEmployeeQuota.UsedAmount` for employee `000160` increased

---

### Exercise 4.3 — Test the Quota Exceeded Path (Guided)

1. In HQ SQL, manually set `UsedAmount = 100.00` for employee `000160` (fully exhausted)
2. Run CDX job GHZ7500 to push the updated value to the channel DB
3. In Store Commerce, add a product and press **Employee Purchase**
4. Enter `000160`
5. Verify the `QuotaExceededDialog` appears with the manager override buttons
6. Press **Cancel Transaction** — verify no discount is applied and the employee ID property is NOT saved on the cart
7. Repeat, but this time press **Manager Override (Full Price)** — verify:
   - No discount is applied (full price)
   - The cart extension property IS saved (for audit logging)
   - Checkout completes normally

---

### Exercise 4.4 — Implement the Generated DataService Call (Independent)

The `EmployeePurchaseOperationRequestHandler.getEmployeeQuota()` method currently uses a **mock implementation** (returns hardcoded quota data). 

**After building the Pos project once**, the Commerce SDK generates:
- `DataService/DataServiceRequests.g.ts` — typed request classes from the CRT controller
- `DataService/DataServiceEntities.g.ts` — typed entity classes

**Task:** Replace the mock `getEmployeeQuota()` method with the real generated DataService call:

```typescript
// Replace the mock implementation with:
import { EmployeeQuota } from "DataService/DataServiceRequests.g";

private getEmployeeQuota(employeeId: string, year: number, month: number) {
    return this.context.runtime.executeAsync(
        new EmployeeQuota.GetEmployeeQuotaInfoRequest(employeeId, year, month)
    );
}
```

Verify that:
- The TypeScript compiler accepts the generated types without errors
- The quota is now fetched from the CRT controller in real time
- The `IsOfflineCache` flag is correctly populated

---

### Exercise 4.5 — Trainee Challenge: Display Remaining Quota on the Cart View

**Goal:** After an employee purchase discount is applied, show the employee's remaining quota as a subtitle or info panel on the Cart View — visible while the cashier adds more items.

**Pattern to follow:** `StoreHoursSample/Pos/ViewExtensions/` — shows how to add a custom app bar command to a standard POS view.

**Tasks:**

1. In `manifest.json`, under `components.extend.views`, add a Cart View extension:
   ```json
   "CartView": {
       "customControls": [
           { "controlName": "GhzQuotaPanel", "htmlPath": "...", "modulePath": "..." }
       ]
   }
   ```
2. Create a `GhzQuotaPanel.ts` view controller that:
   - Calls `GetCurrentCartClientRequest` to check if the cart has the `GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID` extension property
   - If present, calls `GetEmployeeQuotaInfoRequest` to fetch current quota
   - Displays: "Employee XXX — Remaining Quota: $YYY.YY"
3. Update the panel when the cart changes (subscribe to cart change events)

**Key learning:** The difference between a dialog (modal, blocks POS) and a custom view control (inline, non-blocking). Cart view extensions use a different pattern from templated dialogs.

---

## Reference Files
- `Pos/manifest.json`
- `Pos/Operations/EmployeePurchase/EmployeePurchaseOperationRequest.ts`
- `Pos/Operations/EmployeePurchase/EmployeePurchaseOperationResponse.ts`
- `Pos/Operations/EmployeePurchase/EmployeePurchaseOperationRequestFactory.ts`
- `Pos/Operations/EmployeePurchase/EmployeePurchaseOperationRequestHandler.ts`
- `Pos/Dialogs/EmployeeIdInputDialog.ts` / `.html`
- `Pos/Dialogs/QuotaExceededDialog.ts` / `.html`
- `Pos/Triggers/PostCartCheckoutQuotaDeductTrigger.ts`
