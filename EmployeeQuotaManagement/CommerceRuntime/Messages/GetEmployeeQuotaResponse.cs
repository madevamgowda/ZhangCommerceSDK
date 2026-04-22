namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages
{
    using GHZ.EmployeeQuotaManagement.CommerceRuntime.Entities;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;

    /// <summary>
    /// Response to GetEmployeeQuotaRequest. Contains the employee's quota status.
    /// </summary>
    public sealed class GetEmployeeQuotaResponse : Response
    {
        public GetEmployeeQuotaResponse(EmployeeQuotaInfo quotaInfo)
        {
            this.QuotaInfo = quotaInfo;
        }

        public EmployeeQuotaInfo QuotaInfo { get; }
    }
}
