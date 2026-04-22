# Module 5: End-to-End Verification

## Purpose
This module walks through deploying and testing all four layers together. Run these steps in order after completing Modules 1–4.

---

## Step 1: HQ Verification

### 1.1 Verify the Table
```sql
-- Run in HQ database (via SQL Server Profiler or X++ runnable class)
SELECT TOP 5 *
FROM   GHZRetailEmployeeQuota
ORDER  BY LastUpdatedDateTime DESC
```

Or browse the table in AOT > Table browser.

### 1.2 Verify the RTS Methods via Runnable Class
```xpp
// Run this in a DEV environment using Ctrl+F5 on the class
class GHZVerifyQuotaRTS
{
    public static void main(Args _args)
    {
        container getResult = GHZRetailTransactionServiceEx_Extension::ghzGetEmployeeQuotaInfo(
            'USRT', '000160', 2026, 4);

        info(strFmt("Get success: %1, JSON: %2",
            conPeek(getResult, 1),
            conPeek(getResult, 3)));

        container updateResult = GHZRetailTransactionServiceEx_Extension::ghzUpdateEmployeeQuotaUsage(
            'USRT', '000160', 2026, 4, 25.00);

        info(strFmt("Update success: %1, NewUsed: %2",
            conPeek(updateResult, 1),
            conPeek(updateResult, 3)));
    }
}
```
Expected output:
```
Get success: 1, JSON: [{"EmployeeId":"000160","MonthlyQuotaLimit":100.0,"UsedAmount":0.0,"RemainingAmount":100.0,...}]
Update success: 1, NewUsed: 25.00
```

### 1.3 Verify CDX Job
1. `Retail and Commerce > IT > Distribution schedule`
2. Select job `GHZ7500`
3. Press **Run now**
4. Navigate to `Download sessions` — wait for status **Applied**

---

## Step 2: Channel Database Verification

```sql
-- Connect to RetailChannelDatabase on the store's SQL Server

-- Verify the CDX pushed the quota row
SELECT EMPLOYEEID, QUOTAYEAR, QUOTAMONTH, MONTHLYQUOTALIMIT, USEDAMOUNT, REMAININGAMOUNT
FROM   [ext].[GHZEMPLOYEEQUOTACACHEVIEW]
WHERE  EMPLOYEEID = '000160'
  AND  QUOTAYEAR  = 2026
  AND  QUOTAMONTH = 4;
-- Expected: USEDAMOUNT = 25.00 (after the RTS update in Step 1.2), REMAININGAMOUNT = 75.00

-- Verify upgrade history shows both scripts ran
SELECT SCRIPTNAME, UPGRADEDATE
FROM   [crt].[RETAILUPGRADEHISTORY]
WHERE  SCRIPTNAME LIKE 'GHZ%'
ORDER  BY UPGRADEDATE;
-- Expected: two rows for 001_ and 002_
```

---

## Step 3: Scale Unit / CRT Verification

### 3.1 Test the REST Endpoint via Postman

**Prerequisites:** Obtain a bearer token by authenticating to the Commerce Scale Unit.

```
POST https://<your-csu-url>/Commerce/EmployeeQuota/GetEmployeeQuotaInfo
Content-Type: application/json
Authorization: Bearer <token>

Body (JSON):
{
    "employeeId": "000160",
    "year": 2026,
    "month": 4
}
```

**Expected response (200 OK):**
```json
{
    "EmployeeId": "000160",
    "DataAreaId": "USRT",
    "QuotaYear": 2026,
    "QuotaMonth": 4,
    "MonthlyQuotaLimit": 100.00,
    "UsedAmount": 25.00,
    "RemainingAmount": 75.00,
    "IsOfflineCache": false
}
```

### 3.2 Test the Offline Fallback

1. In Store Commerce settings, change the CSU URL to an invalid address (simulates offline)
2. Repeat the Postman call — this time it will fail at the HTTP level (expected)
3. Alternatively, use Store Commerce directly in offline mode:
   - Store Commerce > Settings > Hardware profile > Switch to offline
4. Perform the employee purchase operation — verify quota data is still returned (from channel DB)
5. Check Store Commerce logs (Help > View event log) for the warning: `"RTS not available (offline mode). Falling back to channel DB quota cache."`

---

## Step 4: POS End-to-End Test

### 4.1 Online Happy Path
| Step | Action | Expected Result |
|---|---|---|
| 1 | Add product ($40 item) to cart | Cart shows $40.00 |
| 2 | Press "Employee Purchase" button | EmployeeIdInputDialog opens |
| 3 | Enter `000160`, press Confirm | Quota check runs (brief spinner) |
| 4 | _(quota available: $75 remaining)_ | 20% discount applied: cart shows $32.00 |
| 5 | Confirm message appears | "20% discount applied. Remaining: $75.00" |
| 6 | Complete checkout | POS shows "Employee Purchase Complete" |
| 7 | Check HQ table | `GHZRetailEmployeeQuota.UsedAmount` increased by $32.00 |

### 4.2 Quota Exhausted Path
| Step | Action | Expected Result |
|---|---|---|
| 1 | Set `UsedAmount = 100.00` in HQ SQL | Quota exhausted |
| 2 | Run CDX job GHZ7500 | Channel DB cache updated |
| 3 | Add product to cart | Cart shows item price |
| 4 | Press "Employee Purchase" | EmployeeIdInputDialog opens |
| 5 | Enter `000160` | QuotaExceededDialog opens (warning colors) |
| 6 | Press "Cancel Transaction" | Dialog closes, no discount, no ext property |
| 7 | Press button again, enter `000160` | QuotaExceededDialog again |
| 8 | Press "Manager Override (Full Price)" | Dialog closes, no discount applied |
| 9 | Cart extension property check | `GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID = 000160` is saved |
| 10 | Complete checkout | Normal receipt, no discount, quota logged in HQ |

### 4.3 Offline End-to-End
| Step | Action | Expected Result |
|---|---|---|
| 1 | Switch Store Commerce to offline mode | Status bar shows "Offline" |
| 2 | Add product, press Employee Purchase | Dialog opens |
| 3 | Enter `000160` | Quota fetched from channel DB; console logs offline warning |
| 4 | Discount applied | `IsOfflineCache: true` visible in POS logs |
| 5 | Complete checkout | Offline transaction saved locally |
| 6 | Switch back to online mode | Store Commerce re-syncs |
| 7 | Run P-job in HQ | Offline transaction uploaded to HQ |
| 8 | Check HQ `GHZRetailEmployeeQuota` | `UsedAmount` updated by HQ processing |
| 9 | Run CDX job GHZ7500 | Channel DB cache now reflects HQ-authoritative value |

---

## Step 5: Regression Check

After all four layers are verified, ensure existing functionality is not broken:

| Test | What It Checks |
|---|---|
| Normal sale (no employee purchase) | `CheckoutCartQuotaUpdateTrigger.OnExecuted` reads ext property — finds none, exits cleanly |
| Void transaction | No quota deduction trigger fires (trigger only on CheckoutCartRequest, not VoidCartRequest) |
| Customer order | Extension property survives customer order creation; quota deduction on pickup |
| Returns | Returns should NOT trigger quota deduction (AmountToDeduct would be negative — protected by `if (totalAmount <= 0) return;` in the trigger) |

---

## Common Errors Reference

| Error | Cause | Fix |
|---|---|---|
| Button press does nothing in POS | Operation ID mismatch between Request.ts and manifest.json | Verify both use `60010` |
| "Feature not supported" in online mode | CSU is not running or URL is wrong | Check CSU health endpoint |
| `null` returned from RTS | Parameter count mismatch in `InvokeExtensionMethodRealtimeRequest` | Count parameters in X++ method vs C# call |
| `conPeek` returns wrong value in X++ | Off-by-one (container is 1-indexed in X++) | `conPeek(result, 1)` = index 0 |
| "Permission denied" on channel DB | Missing GRANT statement in SQL script | Re-run scripts; check `sys.database_permissions` |
| CDX download session "Failed" | TargetTableName not found in channel DB | Verify `ext.GHZRETAILEMPLOYEEQUOTACACHE` exists |
| Quota not deducted after checkout | Extension property key mismatch between POS and CRT | Verify both use `GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID` |
| `IsOfflineCache` always true | CRT handler catching all exceptions including logic errors | Only catch `FeatureNotSupportedException` and `CommunicationException` — not all exceptions |
