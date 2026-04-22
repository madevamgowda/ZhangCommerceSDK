namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages
{
    using Microsoft.Dynamics.Commerce.Runtime.Messages;

    /// <summary>
    /// Response to UpdateEmployeeQuotaRequest.
    /// NewUsedAmount reflects what HQ or the channel DB recorded as the updated total.
    /// </summary>
    public sealed class UpdateEmployeeQuotaResponse : Response
    {
        public UpdateEmployeeQuotaResponse(decimal newUsedAmount)
        {
            this.NewUsedAmount = newUsedAmount;
        }

        public decimal NewUsedAmount { get; }
    }
}
