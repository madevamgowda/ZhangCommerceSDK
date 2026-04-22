namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Triggers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime;
    using Microsoft.Dynamics.Commerce.Runtime.DataModel;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime.Services.Messages;

    /// <summary>
    /// Post-checkout trigger that deducts the employee's purchase amount from their monthly quota.
    /// Fires AFTER the CheckoutCartRequest completes (OnExecuted), so the transaction is
    /// already committed. This trigger must never throw — quota update failure is non-fatal.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - IRequestTriggerAsync has two methods: OnExecuting (pre) and OnExecuted (post).
    ///     Use OnExecuting to BLOCK an operation (throw to cancel it).
    ///     Use OnExecuted to perform side effects AFTER success.
    ///     Throwing in OnExecuted does NOT roll back the completed transaction.
    ///
    ///   - The employee ID is passed via a cart extension property set by the POS operation.
    ///     Extension property key: "GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID"
    ///     This is how POS communicates context to CRT without changing request signatures.
    ///     F&amp;O equivalent: passing data via temporary table or global variables — but in
    ///     CRT, extension properties are the correct, version-safe mechanism.
    ///
    ///   - SalesOrder.ExtensionProperties on the response carries the same extension
    ///     properties that were on the cart, because Commerce runtime persists them
    ///     through the checkout flow.
    ///
    ///   - The trigger catches ALL exceptions in its outer try/catch to ensure the
    ///     POS does not receive an error dialog after a successful checkout.
    ///     Log the failure instead, and let CDX reconcile on the next sync.
    /// </summary>
    public class CheckoutCartQuotaUpdateTrigger : IRequestTriggerAsync
    {
        private const string EmployeeIdExtPropertyKey = "GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID";

        public IEnumerable<Type> SupportedRequestTypes =>
            new[] { typeof(CheckoutCartRequest) };

        public Task OnExecuting(Request request)
        {
            // No pre-checkout validation here — quota check is done at the POS level
            // in EmployeePurchaseOperationRequestHandler before the discount is applied.
            return Task.CompletedTask;
        }

        public async Task OnExecuted(Request request, Response response)
        {
            ThrowIf.Null(request, nameof(request));
            ThrowIf.Null(response, nameof(response));

            try
            {
                var checkoutResponse = response as CheckoutCartResponse;
                SalesOrder order = checkoutResponse?.SalesOrder;

                if (order == null)
                {
                    return;
                }

                // Read the employee ID extension property from the completed sales order.
                string employeeId = order.ExtensionProperties?
                    .FirstOrDefault(p =>
                        string.Equals(p.Key, EmployeeIdExtPropertyKey, StringComparison.OrdinalIgnoreCase))
                    ?.Value?.StringValue;

                if (string.IsNullOrWhiteSpace(employeeId))
                {
                    // Not an employee purchase — nothing to deduct.
                    return;
                }

                decimal totalAmount = order.NetAmount;
                if (totalAmount <= 0)
                {
                    return;
                }

                DateTimeOffset now = DateTimeOffset.UtcNow;
                var updateRequest = new UpdateEmployeeQuotaRequest(
                    employeeId,
                    now.Year,
                    now.Month,
                    totalAmount);

                await request.RequestContext
                    .ExecuteAsync<UpdateEmployeeQuotaResponse>(updateRequest)
                    .ConfigureAwait(false);

                request.RequestContext.Logger.LogInformational(
                    nameof(CheckoutCartQuotaUpdateTrigger),
                    $"Quota deduction of {totalAmount:F2} recorded for employee {employeeId}.");
            }
            catch (Exception ex)
            {
                // Non-fatal: log the failure but do not surface it to the POS.
                request.RequestContext.Logger.LogError(
                    nameof(CheckoutCartQuotaUpdateTrigger),
                    $"Failed to update quota after checkout: {ex.Message}");
            }
        }
    }
}
