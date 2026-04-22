# Module 2: Channel Database Layer

## Prerequisites
- SQL Server access to the channel database (RetailChannelDatabase)
- Module 1 complete (CDX job GHZ7500 must exist in HQ)
- A Commerce Scale Unit (CSU) or local offline database

---

## Key Concepts (Read Before Exercises)

### 1. The `ext` Schema — The Only Extension Point
All custom channel DB objects **must** be created in the `[ext]` schema:
- `[ext].[GHZRETAILEMPLOYEEQUOTACACHE]` — your table
- `[ext].[GHZEMPLOYEEQUOTACACHEVIEW]` — your view
- `[ext].[GHZUPDATEEMPLOYEEQUOTACACHE]` — your stored proc

**Never** create objects in `[ax]` or `[crt]`. Those schemas are owned by Microsoft and will be overwritten on Commerce package updates. Your `[ext]` objects survive updates.

### 2. Three Required Grants Per Object
Every custom object needs three grants:
```sql
GRANT ... TO [DataSyncUsersRole];  -- CDX async client (writes rows during download)
GRANT ... TO [UsersRole];          -- CRT scale unit service account
GRANT ... TO [DeployExtensibilityRole]; -- deployment account (runs installer scripts)
```
Missing any one of these will cause `Login failed` or `Permission denied` errors that are difficult to trace because they appear at runtime, not at deploy time.

### 3. RECID Is Mandatory for CDX Download
The CDX framework identifies rows using the `RECID` column as a replication counter. Your cache table **must** have a `RECID bigint NOT NULL` column, and it must be the primary key. CDX will fail silently if it cannot find the RECID column to use as a cursor.

### 4. Idempotent Scripts — Always Guard with OBJECT_ID
Every script must be safe to run multiple times:
```sql
IF (SELECT OBJECT_ID('[ext].[GHZRETAILEMPLOYEEQUOTACACHE]')) IS NULL
BEGIN
    CREATE TABLE ...
END
```
This is equivalent to the `if not exists` pattern in DIXF data packages. The Commerce installer runs all scripts on every deployment — non-idempotent scripts will fail on the second run.

### 5. Computed Column in View vs Stored Column
`REMAININGAMOUNT` is computed in the view (`MONTHLYQUOTALIMIT - USEDAMOUNT`) rather than stored as a column. This is because:
- CDX writes `MONTHLYQUOTALIMIT` and `USEDAMOUNT` from HQ
- If `REMAININGAMOUNT` was a stored column, CDX would need to include it in the subjob field list AND HQ would need a matching calculated field
- A view-computed column is always accurate and requires no CDX changes

---

## Exercises

### Exercise 2.1 — Deploy and Verify the Scripts (Guided)

Run both SQL scripts against your channel database in order:

```sql
-- In SSMS, connect to: [your-machine]\MSSQLSERVER, database: RetailChannelDatabase
-- Run 001 first, then 002
```

After running, verify:

```sql
-- Confirm table exists
SELECT OBJECT_ID('[ext].[GHZRETAILEMPLOYEEQUOTACACHE]')

-- Confirm view exists
SELECT * FROM [ext].[GHZEMPLOYEEQUOTACACHEVIEW]

-- Confirm stored proc exists
SELECT OBJECT_ID('[ext].[GHZUPDATEEMPLOYEEQUOTACACHE]', 'P')

-- Confirm grants are in place (check for DataSyncUsersRole)
SELECT dp.name, p.permission_name, p.state_desc
FROM   sys.database_permissions p
JOIN   sys.database_principals dp ON dp.principal_id = p.grantee_principal_id
WHERE  p.major_id = OBJECT_ID('[ext].[GHZRETAILEMPLOYEEQUOTACACHE]')
```

---

### Exercise 2.2 — Simulate a CDX Download (Guided)

After completing Exercise 1.4 (CDX job registered) and Exercise 1.1 (test record in HQ):

1. In HQ, navigate to `Retail and Commerce > IT > Distribution schedule`
2. Select job `GHZ7500`
3. Press **Run now**
4. Navigate to `Retail and Commerce > IT > Commerce Data Exchange > Download sessions`
5. Wait for the session to reach **Applied** status

Then verify in the channel DB:

```sql
SELECT *
FROM   [ext].[GHZRETAILEMPLOYEEQUOTACACHE]
WHERE  EMPLOYEEID = '000160'
```

You should see the row you created in Exercise 1.1 (EmployeeId=000160, MonthlyQuotaLimit=100.00, UsedAmount=0.00).

Also verify the view computes REMAININGAMOUNT correctly:

```sql
SELECT EMPLOYEEID, MONTHLYQUOTALIMIT, USEDAMOUNT, REMAININGAMOUNT
FROM   [ext].[GHZEMPLOYEEQUOTACACHEVIEW]
WHERE  EMPLOYEEID = '000160'
-- Expected: REMAININGAMOUNT = 100.00 - 0.00 = 100.00
```

---

### Exercise 2.3 — Test the Offline Update Stored Proc (Guided)

Simulate what happens when the CRT calls the stored proc in offline mode:

```sql
EXEC [ext].[GHZUPDATEEMPLOYEEQUOTACACHE]
    @employeeId     = '000160',
    @year           = 2026,
    @month          = 4,
    @amountToDeduct = 45.00,
    @quotaLimit     = 100.00

-- Verify the update
SELECT EMPLOYEEID, USEDAMOUNT, REMAININGAMOUNT
FROM   [ext].[GHZEMPLOYEEQUOTACACHEVIEW]
WHERE  EMPLOYEEID = '000160'
-- Expected: USEDAMOUNT = 45.00, REMAININGAMOUNT = 55.00
```

Call it again with `@amountToDeduct = 70.00`:

```sql
EXEC [ext].[GHZUPDATEEMPLOYEEQUOTACACHE]
    @employeeId     = '000160',
    @year           = 2026,
    @month          = 4,
    @amountToDeduct = 70.00,
    @quotaLimit     = 100.00

-- USEDAMOUNT should now be 115.00 (over the $100 limit — quota exhausted)
SELECT EMPLOYEEID, USEDAMOUNT, REMAININGAMOUNT
FROM   [ext].[GHZEMPLOYEEQUOTACACHEVIEW]
WHERE  EMPLOYEEID = '000160'
```

**Question:** The REMAININGAMOUNT is now negative (-15.00). Should the stored proc enforce the limit? Why or why not? What are the trade-offs? (Hint: consider the offline reconciliation scenario)

---

### Exercise 2.4 — Investigate Script Upgrade History

```sql
-- The Commerce installer logs every script execution here:
SELECT *
FROM   [crt].[RETAILUPGRADEHISTORY]
WHERE  SCRIPTNAME LIKE 'GHZ%'
ORDER  BY UPGRADEDATE DESC
```

This table is the channel DB's equivalent of the `SysSetupLog` in F&O. Use it to verify which scripts have run and when. If you need to re-run a script (e.g., after fixing a bug), delete the row from this table first.

---

### Exercise 2.5 — Trainee Challenge: CDX Upload Direction

**Scenario:** After offline purchases are synced to HQ via the P-job, you want HQ to push back the updated quota to the channel DB automatically.

**Explain (no code required) why the following happens:**
1. A cashier makes an offline purchase of $45 for employee 000160
2. The stored proc runs: channel DB cache shows UsedAmount = 45.00
3. The store comes back online
4. The P-job uploads the transaction to HQ
5. HQ calls `ghzUpdateEmployeeQuotaUsage` during statement posting — now HQ shows UsedAmount = 45.00
6. CDX job GHZ7500 runs and pushes HQ's row back to channel DB
7. What happens to the channel DB cache record?

**Then implement:** Add an `IsReconciled` bit column to `GHZRETAILEMPLOYEEQUOTACACHE` (write a `003_AddIsReconciled.sql` script). Set it to 0 when the stored proc writes offline, and rely on CDX overwriting it with 1 when the authoritative HQ value arrives. Modify the CRT offline fallback to log a warning when `IsReconciled = 0`.

---

## Reference Files
- `ChannelDatabase/Scripts/001_CreateEmployeeQuotaCache.sql`
- `ChannelDatabase/Scripts/002_CreateViewsAndStoredProcs.sql`
