# Module 3: CRT (Commerce Runtime) Layer

## Prerequisites
- Visual Studio 2022 with .NET SDK
- NuGet access to the Commerce SDK packages (nuget.config pointing to the Commerce SDK feed)
- Module 1 and 2 complete
- A Commerce Scale Unit (local or cloud-hosted) for deployment testing

---

## Key Concepts (Read Before Exercises)

### 1. `IRequestHandlerAsync` — The CRT Handler Pattern
```
F&O: X++ Service class method (e.g., SalesOrderService.createSalesOrder())
CRT: IRequestHandlerAsync.Execute(Request) → Response
```
The handler is discovered automatically by the CRT assembly scanner — no XML registration is needed when using the Commerce SDK (9.36+). Just reference the assembly from the ScaleUnit project.

### 2. `CommerceEntity` vs Plain DTO
Use `CommerceEntity` when the entity is returned from a `DatabaseContext.ReadEntityAsync` query:
- Properties must use the `this[columnName]` dictionary accessor
- Column names must match the channel DB view/table column names exactly (case-insensitive)
- Use `[Column("COLUMNNAME")]` attribute to map to the DB column

Use a plain C# class (DTO) when the entity is only used in-memory and never read from the DB directly.

### 3. `FeatureNotSupportedException` — The Offline Signal
This is the single most critical pattern for F&O developers to learn. When Store Commerce switches to offline mode, any call to `InvokeExtensionMethodRealtimeRequest` throws `FeatureNotSupportedException`. **You must catch this** and provide a channel DB fallback. If you don't, your operation will fail entirely in offline mode.

```csharp
try
{
    // Online: call HQ via RTS
    var rtsResp = await context.ExecuteAsync<InvokeExtensionMethodRealtimeResponse>(extensionReq);
}
catch (FeatureNotSupportedException)
{
    // Offline: read from channel DB
    return await GetFromChannelDbAsync(request);
}
catch (CommunicationException)
{
    // Network failure: same fallback
    return await GetFromChannelDbAsync(request);
}
```

### 4. `DatabaseContext` and `SqlPagedQuery`
```
F&O: X++ table select statement (select firstonly quotaTable where ...)
CRT: DatabaseContext.ReadEntityAsync<T>(SqlPagedQuery query)
```
Direct SQL strings are prohibited in CRT. Always use `SqlPagedQuery` with parameterized `@param` syntax to prevent SQL injection.

### 5. `IRequestTriggerAsync` — Pre and Post Hooks
```
F&O: Pre/Post event handlers on table/form methods
CRT: OnExecuting() → before the handler runs; OnExecuted() → after the handler succeeds
```
- `OnExecuting`: throw to cancel the operation (e.g., validation failure)
- `OnExecuted`: perform side effects (e.g., quota deduction) — throwing here does NOT undo the completed operation

---

## Exercises

### Exercise 3.1 — Build the Project (Guided)

1. Open `GHZ.EmployeeQuotaManagement.sln` in Visual Studio
2. Restore NuGet packages (`dotnet restore` or VS > Build > Restore)
3. Build the solution (`Ctrl+Shift+B`)
4. Verify no build errors. Common issues:
   - `CommerceSdkPackagesVersion` not resolved → check `repo.props` is in the parent folder
   - Missing `Microsoft.Dynamics.Commerce.Sdk.Runtime` → check NuGet feed in `nuget.config`

If you cannot connect to the NuGet feed, copy the NuGet feed URL from `StoreHoursSample/` or `GasStationSample/` which are known to work.

---

### Exercise 3.2 — Trace the Online RTS Call (Guided)

Open `GetEmployeeQuotaDataService.cs` and locate the `InvokeExtensionMethodRealtimeRequest` call:

```csharp
var extensionRequest = new InvokeExtensionMethodRealtimeRequest(
    "ghzGetEmployeeQuotaInfo",   // must match X++ method name exactly
    dataAreaId,                   // parameter 1
    request.EmployeeId,           // parameter 2
    request.Year,                 // parameter 3
    request.Month);               // parameter 4
```

**Trace exercise:** Map each parameter to its X++ counterpart:

| C# Parameter | X++ Method Signature |
|---|---|
| `"ghzGetEmployeeQuotaInfo"` | `public static container ghzGetEmployeeQuotaInfo(` |
| `dataAreaId` | `DataAreaId _dataAreaId,` |
| `request.EmployeeId` | `RetailStaffId _employeeId,` |
| `request.Year` | `int _year,` |
| `request.Month` | `int _month)` |

**Question:** What happens if you add an extra parameter in C# that doesn't exist in the X++ method? What if you remove one? Test both cases by temporarily modifying the call.

---

### Exercise 3.3 — Implement the `IsApproachingLimit` Warning (Independent)

**Goal:** Add a warning indicator when an employee has used 80% or more of their quota.

**Tasks:**

1. Add `IsApproachingLimit` as a `[DataMember] public bool` property to `EmployeeQuotaInfo.cs`
   (not a `[Column]` property — it is computed, not stored in the DB)

2. In `GetEmployeeQuotaDataService.cs`, after building the `quotaInfo` object (both online and offline paths), add:
   ```csharp
   quotaInfo.IsApproachingLimit = 
       quotaInfo.MonthlyQuotaLimit > 0 &&
       (quotaInfo.UsedAmount / quotaInfo.MonthlyQuotaLimit) >= 0.80m;
   ```

3. Test via Postman: set UsedAmount to 80.00 in the channel DB, then call the REST endpoint. Verify `IsApproachingLimit` is `true` in the JSON response.

4. In the POS handler (`EmployeePurchaseOperationRequestHandler.ts`), read the flag and show an additional `ShowMessageDialogClientRequest` warning before applying the discount.

---

### Exercise 3.4 — Verify the Checkout Trigger (Guided + Independent)

The `CheckoutCartQuotaUpdateTrigger` fires **after** checkout completes. To verify it works:

1. Deploy the ScaleUnit package (or run locally via the Commerce SDK debug profile)
2. Set a breakpoint in `CheckoutCartQuotaUpdateTrigger.OnExecuted()`
3. In Store Commerce, initiate an employee purchase for employee `000160`
4. Complete checkout
5. Verify the breakpoint is hit and `employeeId` is populated correctly
6. Verify `UpdateEmployeeQuotaRequest` is dispatched with the correct amount

**Question to investigate:** The trigger reads `order.NetAmount`. Research what `NetAmount` represents versus `TotalAmount` vs `GrossAmount` on `SalesOrder`. Which one should represent the employee's actual spend for quota purposes? Modify the trigger to use the most appropriate amount.

---

### Exercise 3.5 — Trainee Challenge: Manager Override Audit Request

**Goal:** When a manager override is used (quota exhausted but cashier proceeds), log it to a new CRT request pair that writes to a channel DB table.

**Tasks:**

1. Create a new table `GHZRetailEmployeeQuotaOverride` in HQ with:
   - `EmployeeId`, `ManagerId`, `TransactionId`, `OverrideAmount`, `OverrideDatetime`

2. Create channel DB table `[ext].[GHZEMPQUOTAOVERRIDE]` with a CDX **upload** subjob
   (direction: channel → HQ, set `IsUpload="true"` in the seed data XML)

3. Create `SaveQuotaOverrideRequest` / `SaveQuotaOverrideResponse` in CRT

4. Create `SaveQuotaOverrideDataService` that writes to `[ext].[GHZEMPQUOTAOVERRIDE]` via stored proc

5. In `EmployeePurchaseOperationRequestHandler.handleQuotaExceededAsync()`, when `managerOverrideApproved = true`, dispatch the new request before completing

**Key learning:** CDX upload subjobs (channel → HQ) work differently from download:
- You must add a `ReplicationCounterFieldName` pointing to a monotonically increasing field
- The P-job is responsible for uploading — it runs on a schedule
- The HQ table must have a corresponding data entity or CDX mapping to receive the rows

---

## Reference Files
- `CommerceRuntime/Entities/EmployeeQuotaInfo.cs`
- `CommerceRuntime/Messages/GetEmployeeQuotaRequest.cs`
- `CommerceRuntime/Messages/GetEmployeeQuotaResponse.cs`
- `CommerceRuntime/Messages/UpdateEmployeeQuotaRequest.cs`
- `CommerceRuntime/Messages/UpdateEmployeeQuotaResponse.cs`
- `CommerceRuntime/RequestHandlers/GetEmployeeQuotaDataService.cs`
- `CommerceRuntime/RequestHandlers/UpdateEmployeeQuotaDataService.cs`
- `CommerceRuntime/Triggers/CheckoutCartQuotaUpdateTrigger.cs`
- `CommerceRuntime/Controllers/EmployeeQuotaController.cs`
