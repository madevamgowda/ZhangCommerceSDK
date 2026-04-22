namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.RequestHandlers
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.Globalization;
    using System.Linq;
    using System.Threading.Tasks;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Entities;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime;
    using Microsoft.Dynamics.Commerce.Runtime.Data;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime.RealtimeServices.Messages;
    using Microsoft.Dynamics.Commerce.Runtime.Services.Messages;

    /// <summary>
    /// Handles GetEmployeeQuotaRequest.
    /// Online path  : Calls HQ via InvokeExtensionMethodRealtimeRequest → ghzGetEmployeeQuotaInfo.
    /// Offline path : Falls back to channel DB view GHZEMPLOYEEQUOTACACHEVIEW when
    ///               FeatureNotSupportedException or CommunicationException is caught.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - IRequestHandlerAsync allows one class to handle multiple request types.
    ///     The SupportedRequestTypes property is the routing key — add additional
    ///     typeof(...) entries if you want this handler to process other requests.
    ///
    ///   - InvokeExtensionMethodRealtimeRequest("ghzGetEmployeeQuotaInfo", ...)
    ///     Parameters after the method name are positional. They must match the
    ///     X++ method signature EXACTLY:
    ///       ghzGetEmployeeQuotaInfo(DataAreaId, EmployeeId, year, month)
    ///     Mismatch in count or type causes a silent null return from HQ.
    ///
    ///   - FeatureNotSupportedException is the Commerce SDK's offline signal.
    ///     It is thrown when the Store Commerce app is in offline (local DB) mode.
    ///     ALWAYS catch this exception and provide a channel DB fallback for any
    ///     handler that calls RTS. Failing to do so breaks the offline scenario entirely.
    ///
    ///   - CommunicationException covers network failures (firewall, CSU down, etc.).
    ///     Both exceptions should redirect to the same offline fallback.
    ///
    ///   - GetChannelConfiguration().InventLocationDataAreaId gives you the legal entity
    ///     (company) for the current store — equivalent to DataAreaId in X++.
    /// </summary>
    public class GetEmployeeQuotaDataService : IRequestHandlerAsync
    {
        public IEnumerable<Type> SupportedRequestTypes =>
            new[] { typeof(GetEmployeeQuotaRequest) };

        public async Task<Response> Execute(Request request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (request.GetType() == typeof(GetEmployeeQuotaRequest))
            {
                return await this.GetEmployeeQuotaAsync((GetEmployeeQuotaRequest)request).ConfigureAwait(false);
            }

            throw new NotSupportedException(
                string.Format(CultureInfo.InvariantCulture, "Request '{0}' is not supported.", request.GetType()));
        }

        private async Task<Response> GetEmployeeQuotaAsync(GetEmployeeQuotaRequest request)
        {
            ThrowIf.Null(request, nameof(request));

            EmployeeQuotaInfo quotaInfo = null;

            // -------------------------------------------------------
            // ONLINE PATH: Real-time service call to HQ
            // -------------------------------------------------------
            try
            {
                string dataAreaId = request.RequestContext
                    .GetChannelConfiguration().InventLocationDataAreaId;

                // Method name must match the X++ static method name exactly (case-sensitive).
                // Parameters are positional — order must match the X++ method signature.
                var extensionRequest = new InvokeExtensionMethodRealtimeRequest(
                    "ghzGetEmployeeQuotaInfo",
                    dataAreaId,
                    request.EmployeeId,
                    request.Year,
                    request.Month);

                InvokeExtensionMethodRealtimeResponse rtsResponse =
                    await request.RequestContext
                        .ExecuteAsync<InvokeExtensionMethodRealtimeResponse>(extensionRequest)
                        .ConfigureAwait(false);

                ReadOnlyCollection<object> results = rtsResponse.Result;

                // Container contract: index 0 = bool success, index 1 = error string, index 2 = JSON
                bool success = Convert.ToBoolean(results[0]);
                if (!success)
                {
                    string errorMsg = Convert.ToString(results[1]);
                    throw new CommerceException(
                        "GHZ_QUOTA_RTS_ERROR",
                        ExceptionSeverity.Warning,
                        null,
                        $"HQ quota read failed: {errorMsg}");
                }

                string quotaJson = Convert.ToString(results[2]);

                // Deserialize the JSON array returned by HQ.
                // The JSON was produced by RetailTransactionService::SerializeToJson in X++.
                var deserialized = SerializationHelper
                    .DeserializeObjectDataContractFromJson<EmployeeQuotaInfo[]>(quotaJson);

                quotaInfo = deserialized?.FirstOrDefault();
                if (quotaInfo != null)
                {
                    quotaInfo.IsOfflineCache = false;
                }
            }
            catch (FeatureNotSupportedException)
            {
                // Store is in offline mode — fall back to channel DB cache.
                request.RequestContext.Logger.LogWarning(
                    nameof(GetEmployeeQuotaDataService),
                    "RTS not available (offline mode). Falling back to channel DB quota cache.");

                quotaInfo = await this.GetQuotaFromChannelDbAsync(request).ConfigureAwait(false);
                if (quotaInfo != null)
                {
                    quotaInfo.IsOfflineCache = true;
                }
            }
            catch (CommunicationException)
            {
                // Network failure — same offline fallback.
                request.RequestContext.Logger.LogWarning(
                    nameof(GetEmployeeQuotaDataService),
                    "RTS communication error. Falling back to channel DB quota cache.");

                quotaInfo = await this.GetQuotaFromChannelDbAsync(request).ConfigureAwait(false);
                if (quotaInfo != null)
                {
                    quotaInfo.IsOfflineCache = true;
                }
            }

            // If no record found anywhere, return a default full-quota object.
            // This handles the case where the employee has never made a purchase.
            if (quotaInfo == null)
            {
                quotaInfo = new EmployeeQuotaInfo
                {
                    EmployeeId        = request.EmployeeId,
                    QuotaYear         = request.Year,
                    QuotaMonth        = request.Month,
                    MonthlyQuotaLimit = 500.00m,
                    UsedAmount        = 0.00m,
                    RemainingAmount   = 500.00m,
                    IsOfflineCache    = false
                };
            }

            return new GetEmployeeQuotaResponse(quotaInfo);
        }

        // -------------------------------------------------------
        // OFFLINE PATH: Channel DB cache query
        // -------------------------------------------------------
        private async Task<EmployeeQuotaInfo> GetQuotaFromChannelDbAsync(GetEmployeeQuotaRequest request)
        {
            using (DatabaseContext databaseContext = new DatabaseContext(request.RequestContext))
            {
                // SqlPagedQuery maps directly to a view or table in the channel DB.
                // Column names in the ColumnSet must match the [Column] attributes on EmployeeQuotaInfo.
                var query = new SqlPagedQuery(QueryResultSettings.SingleRecord)
                {
                    DatabaseSchema = "ext",
                    Select = new ColumnSet(
                        "EMPLOYEEID",
                        "DATAAREAID",
                        "QUOTAYEAR",
                        "QUOTAMONTH",
                        "MONTHLYQUOTALIMIT",
                        "USEDAMOUNT",
                        "REMAININGAMOUNT"),
                    From  = "GHZEMPLOYEEQUOTACACHEVIEW",
                    Where = "EMPLOYEEID = @employeeId AND QUOTAYEAR = @year AND QUOTAMONTH = @month",
                };

                query.Parameters["@employeeId"] = request.EmployeeId;
                query.Parameters["@year"]       = request.Year;
                query.Parameters["@month"]      = request.Month;

                var results = await databaseContext
                    .ReadEntityAsync<EmployeeQuotaInfo>(query)
                    .ConfigureAwait(false);

                return results?.FirstOrDefault();
            }
        }
    }
}
