namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.RequestHandlers
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.Globalization;
    using System.Threading.Tasks;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime;
    using Microsoft.Dynamics.Commerce.Runtime.Data;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime.RealtimeServices.Messages;

    /// <summary>
    /// Handles UpdateEmployeeQuotaRequest.
    /// Online path  : Calls HQ via RTS → ghzUpdateEmployeeQuotaUsage (writes to GHZRetailEmployeeQuota).
    /// Offline path : Updates channel DB cache via stored proc GHZUPDATEEMPLOYEEQUOTACACHE.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - This handler is intentionally non-fatal on failure. The transaction is already
    ///     committed when this runs (called from OnExecuted of CheckoutCartQuotaUpdateTrigger).
    ///     A quota update failure must never roll back a completed sale.
    ///
    ///   - Offline writes to the channel DB are temporary. When the P-job uploads
    ///     the transaction to HQ, HQ processes it via its own business logic. Then,
    ///     when CDX job GHZ7500 runs, it pushes the HQ-authoritative quota back to
    ///     the channel DB, overwriting any locally-modified values.
    ///     This is eventual consistency — acceptable for quota data.
    ///
    ///   - ExecuteStoredProcedureNonQueryAsync does not return rows. Use it for
    ///     INSERT/UPDATE operations. For SELECT operations, use ReadEntityAsync.
    /// </summary>
    public class UpdateEmployeeQuotaDataService : IRequestHandlerAsync
    {
        private const decimal DefaultQuotaLimit = 500.00m;

        public IEnumerable<Type> SupportedRequestTypes =>
            new[] { typeof(UpdateEmployeeQuotaRequest) };

        public async Task<Response> Execute(Request request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (request.GetType() == typeof(UpdateEmployeeQuotaRequest))
            {
                return await this.UpdateEmployeeQuotaAsync((UpdateEmployeeQuotaRequest)request).ConfigureAwait(false);
            }

            throw new NotSupportedException(
                string.Format(CultureInfo.InvariantCulture, "Request '{0}' is not supported.", request.GetType()));
        }

        private async Task<Response> UpdateEmployeeQuotaAsync(UpdateEmployeeQuotaRequest request)
        {
            ThrowIf.Null(request, nameof(request));

            string dataAreaId = request.RequestContext
                .GetChannelConfiguration().InventLocationDataAreaId;

            // -------------------------------------------------------
            // ONLINE PATH: Real-time service call to HQ
            // -------------------------------------------------------
            try
            {
                var extensionRequest = new InvokeExtensionMethodRealtimeRequest(
                    "ghzUpdateEmployeeQuotaUsage",
                    dataAreaId,
                    request.EmployeeId,
                    request.Year,
                    request.Month,
                    request.AmountToDeduct);

                InvokeExtensionMethodRealtimeResponse rtsResponse =
                    await request.RequestContext
                        .ExecuteAsync<InvokeExtensionMethodRealtimeResponse>(extensionRequest)
                        .ConfigureAwait(false);

                ReadOnlyCollection<object> results = rtsResponse.Result;
                bool success = Convert.ToBoolean(results[0]);

                if (!success)
                {
                    // Non-fatal: log and return gracefully. CDX will reconcile.
                    string errorMsg = Convert.ToString(results[1]);
                    request.RequestContext.Logger.LogWarning(
                        nameof(UpdateEmployeeQuotaDataService),
                        $"HQ quota update failed for employee {request.EmployeeId}: {errorMsg}. CDX will reconcile on next sync.");

                    return new UpdateEmployeeQuotaResponse(request.AmountToDeduct);
                }

                decimal newUsedAmount = decimal.Parse(
                    Convert.ToString(results[2]),
                    CultureInfo.InvariantCulture);

                return new UpdateEmployeeQuotaResponse(newUsedAmount);
            }
            catch (FeatureNotSupportedException)
            {
                // Offline mode — update the local channel DB cache.
                request.RequestContext.Logger.LogWarning(
                    nameof(UpdateEmployeeQuotaDataService),
                    $"RTS not available. Updating channel DB quota cache for employee {request.EmployeeId}.");

                await this.UpdateChannelDbCacheAsync(request).ConfigureAwait(false);
                return new UpdateEmployeeQuotaResponse(request.AmountToDeduct);
            }
            catch (CommunicationException)
            {
                // Network failure — update channel DB cache.
                request.RequestContext.Logger.LogWarning(
                    nameof(UpdateEmployeeQuotaDataService),
                    $"RTS communication error. Updating channel DB quota cache for employee {request.EmployeeId}.");

                await this.UpdateChannelDbCacheAsync(request).ConfigureAwait(false);
                return new UpdateEmployeeQuotaResponse(request.AmountToDeduct);
            }
        }

        private async Task UpdateChannelDbCacheAsync(UpdateEmployeeQuotaRequest request)
        {
            using (DatabaseContext databaseContext = new DatabaseContext(request.RequestContext))
            {
                ParameterSet parameters = new ParameterSet();
                parameters["@employeeId"]     = request.EmployeeId;
                parameters["@year"]           = request.Year;
                parameters["@month"]          = request.Month;
                parameters["@amountToDeduct"] = request.AmountToDeduct;
                parameters["@quotaLimit"]     = DefaultQuotaLimit;

                await databaseContext.ExecuteStoredProcedureNonQueryAsync(
                    "[ext].[GHZUPDATEEMPLOYEEQUOTACACHE]",
                    parameters,
                    resultSettings: null)
                    .ConfigureAwait(false);
            }
        }
    }
}
