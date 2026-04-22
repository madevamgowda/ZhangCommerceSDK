# Module 1: HQ Layer (X++)

## Prerequisites
- Access to a D365 FO development environment (VHD or cloud-hosted)
- Visual Studio with D365 development tools
- Basic understanding of AOT tables, EDT, and X++ classes

---

## Key Concepts (Read Before Exercises)

### 1. Class Extensions vs Inheritance
In F&O, you can subclass or use CoC (Chain of Command). In Commerce, `RetailTransactionServiceEx` is a **sealed framework class** — you cannot subclass it. The only supported extension mechanism is `[ExtensionOf(classStr(RetailTransactionServiceEx))]`.

```xpp
// CORRECT — extension class
[ExtensionOf(classStr(RetailTransactionServiceEx))]
public final class GHZRetailTransactionServiceEx_Extension
{
    public static container ghzGetEmployeeQuotaInfo(...) { ... }
}

// WRONG — this will compile but the method won't be discoverable by the RTS framework
public class MyService extends RetailTransactionServiceEx { ... }
```

### 2. The `container` Return Contract
Every RTS method **must** return a `container`. The CRT framework reads it by index:
- `index 0` → `bool` (true = success)
- `index 1` → `str` (error message; empty on success)
- `index 2+` → payload (JSON string, amount, ID, etc.)

If you return a container with `index 0 = false`, the CRT handler will surface the error message in `index 1` to the POS as a CommerceException.

### 3. `ttsbegin` / `ttscommit` / `ttsabort`
Any database write in an RTS method must be wrapped in a transaction:
```xpp
ttsbegin;
// ... table.update() or table.insert()
ttscommit;
```
In the `catch` block, always call `ttsabort` before returning an error container. Forgetting `ttsabort` leaves an open transaction that causes `"Cannot create a new transaction"` errors on the next call.

### 4. `SaveDataPerCompany = No` with Explicit DataAreaId
The `GHZRetailEmployeeQuota` table uses `SaveDataPerCompany = No` because we store `DataAreaId` as an explicit field. This pattern is used when:
- The same employee may work across legal entities
- CDX needs a flat table without company-based row-level security
- The table is synchronized to the channel DB which has no company context

### 5. CDX Seed Data XML
The CDX job and subjob are defined in an XML resource file, not in code. The file is registered via a `[SubscribesTo]` delegate. After deploying the model, you must run **Initialize** in HQ (`Retail and Commerce > IT > Distribution schedule`) to load the new job into the database.

---

## Exercises

### Exercise 1.1 — Create the Table (Guided)

Open the provided `GHZRetailEmployeeQuota.xml` in AOT and deploy the model. Then:

1. Navigate to **AOT > Tables > GHZRetailEmployeeQuota**
2. Open the table in the table browser and verify the schema matches:
   - `EmployeeId` (String 25, EDT: RetailStaffId)
   - `DataAreaId` (String 4, EDT: DataAreaId)
   - `QuotaYear` (Int)
   - `QuotaMonth` (Int)
   - `MonthlyQuotaLimit` (Real, EDT: AmountCur)
   - `UsedAmount` (Real, EDT: AmountCur)
   - `LastUpdatedDateTime` (UtcDateTime)
3. Verify that `UniqueIdx` exists on `(EmployeeId, DataAreaId, QuotaYear, QuotaMonth)`

**Insert a test record using the table browser:**
- EmployeeId: `000160`
- DataAreaId: `USRT`
- QuotaYear: current year
- QuotaMonth: current month
- MonthlyQuotaLimit: `100.00` (deliberately low for testing)
- UsedAmount: `0.00`

---

### Exercise 1.2 — Test the RTS Read Method

Write and run a **Runnable class** that calls `ghzGetEmployeeQuotaInfo` directly:

```xpp
class GHZTestQuotaRead
{
    public static void main(Args _args)
    {
        container result = GHZRetailTransactionServiceEx_Extension::ghzGetEmployeeQuotaInfo(
            'USRT',      // DataAreaId — change to your legal entity
            '000160',    // EmployeeId — must exist in GHZRetailEmployeeQuota
            2026,        // Year
            4            // Month
        );

        bool    success   = conPeek(result, 1);
        str     errorMsg  = conPeek(result, 2);
        str     quotaJson = conPeek(result, 3);

        if (success)
        {
            info(strFmt("SUCCESS. JSON: %1", quotaJson));
        }
        else
        {
            error(strFmt("FAILED: %1", errorMsg));
        }
    }
}
```

**Expected output:** `INFO: SUCCESS. JSON: [{"EmployeeId":"000160","MonthlyQuotaLimit":100.0,...}]`

**Common mistake:** `conPeek` uses 1-based indexing, but the container contract is documented as 0-based. Map carefully:
- `conPeek(result, 1)` → index 0 → bool success
- `conPeek(result, 2)` → index 1 → error message
- `conPeek(result, 3)` → index 2 → JSON payload

---

### Exercise 1.3 — Test the RTS Write Method

Extend the runnable class to call `ghzUpdateEmployeeQuotaUsage`:

```xpp
container updateResult = GHZRetailTransactionServiceEx_Extension::ghzUpdateEmployeeQuotaUsage(
    'USRT',
    '000160',
    2026,
    4,
    75.00   // deduct $75 from quota
);

bool    updateSuccess   = conPeek(updateResult, 1);
str     newUsedAmount   = conPeek(updateResult, 3);
info(strFmt("New used amount: %1", newUsedAmount));
```

Then verify in the table browser that `UsedAmount` is now `75.00`.

Call it again with `75.00` — verify `UsedAmount` becomes `150.00` (over the $100 limit).
This simulates what happens after two employee purchases.

---

### Exercise 1.4 — CDX Registration (Independent)

**Goal:** Register the CDX seed data and verify the GHZ7500 job appears in HQ.

1. Deploy the `GHZCDXSeedDataEventHandler` class and `RetailCDXSeedDataAX7_GHZEmpQuota.xml` resource
2. Navigate to `Retail and Commerce > IT > Distribution schedule`
3. Press **Initialize** (or **Initialize all**)
4. Verify job `GHZ7500` appears in the list with the name "Employee Purchase Quota Sync"
5. Click into the job and verify the `GHZRetailEmployeeQuota` subjob exists
6. Verify the subjob field list contains all 8 fields from the XML

**Question to answer:** Why does the TargetTableName differ from the AxTableName? What would happen if they were the same?

---

### Exercise 1.5 — Trainee Challenge: Add a Store-Level Quota Override

**Goal:** Allow different stores to have different quota limits (e.g., flagship store: $1000, outlet: $200).

**Tasks:**
1. Add a `StoreId` field (EDT: `RetailStoreId`) to `GHZRetailEmployeeQuota`
2. Add a `StoreQuotaLimit` field (EDT: `AmountCur`) — the store-specific override
3. Modify `ghzGetEmployeeQuotaInfo` to return `StoreQuotaLimit` in the data contract if it is set (non-zero), otherwise fall back to `MonthlyQuotaLimit`
4. Add the new fields to the CDX seed data XML `AxFields` list
5. Update the channel DB table (new script `003_AddStoreQuotaLimit.sql`) and view

**Key learning:** When you add a field to an existing CDX subjob, you do NOT need to re-run Initialize. You only need to add the field to the `AxFields` XML and re-deploy. The next CDX run will pick up the new field.

---

## Reference Files
- `HQ/GHZEmployeeQuota/GHZEmployeeQuota/AxTable/GHZRetailEmployeeQuota.xml`
- `HQ/GHZEmployeeQuota/GHZEmployeeQuota/AxClass/GHZRetailTransactionServiceEx_Extension.xml`
- `HQ/GHZEmployeeQuota/GHZEmployeeQuota/AxClass/GHZEmployeeQuotaInfo.xml`
- `HQ/GHZEmployeeQuota/GHZEmployeeQuota/AxClass/GHZCDXSeedDataEventHandler.xml`
- `HQ/GHZEmployeeQuota/GHZEmployeeQuota/AxResource/RetailCDXSeedDataAX7_GHZEmpQuota.xml`
