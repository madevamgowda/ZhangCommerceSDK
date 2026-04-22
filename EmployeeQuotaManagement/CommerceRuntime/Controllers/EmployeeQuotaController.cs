namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Controllers
{
    using System.Threading.Tasks;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Entities;
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages;
    using Microsoft.Dynamics.Commerce.Runtime.Hosting.Contracts;

    /// <summary>
    /// Exposes the employee quota query as a REST API endpoint on the Scale Unit.
    /// The POS generated DataService files (DataServiceRequests.g.ts) are produced
    /// from this controller's metadata during the Pos project build.
    ///
    /// Endpoint: POST [CSU]/Commerce/EmployeeQuota/GetEmployeeQuotaInfo
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - IController is the CRT REST controller base. It is equivalent to an
    ///     AIF service class in AX 2012 — it exposes operations over HTTP.
    ///   - [RoutePrefix("EmployeeQuota")] sets the URL segment after /Commerce/.
    ///   - [BindEntity(typeof(T))] tells the OData layer what entity type is returned.
    ///   - [Authorization(...)] restricts which caller roles can invoke this action.
    ///     CommerceRoles.Employee allows Store Commerce users.
    ///     CommerceRoles.Device allows the Scale Unit itself (for server-side calls).
    ///   - The controller method creates a Request, passes it to the CRT pipeline
    ///     via context.ExecuteAsync, and returns the Response data.
    ///     The controller does NOT contain business logic — that belongs in handlers.
    /// </summary>
    [RoutePrefix("EmployeeQuota")]
    [BindEntity(typeof(EmployeeQuotaInfo))]
    public class EmployeeQuotaController : IController
    {
        /// <summary>
        /// Retrieves the current monthly quota status for an employee.
        /// Called by the POS EmployeePurchaseOperationRequestHandler via generated DataService.
        /// </summary>
        [HttpPost]
        [Authorization(CommerceRoles.Employee, CommerceRoles.Device)]
        public async Task<EmployeeQuotaInfo> GetEmployeeQuotaInfo(
            IEndpointContext context,
            string employeeId,
            int year,
            int month)
        {
            var request  = new GetEmployeeQuotaRequest(employeeId, year, month);
            var response = await context.ExecuteAsync<GetEmployeeQuotaResponse>(request).ConfigureAwait(false);
            return response.QuotaInfo;
        }
    }
}
