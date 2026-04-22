namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages
{
    using System.Runtime.Serialization;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;

    /// <summary>
    /// Request to deduct a purchase amount from an employee's monthly quota.
    /// Dispatched by CheckoutCartQuotaUpdateTrigger after a successful checkout.
    /// In online mode: writes to HQ via RTS. In offline mode: updates channel DB cache.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - This request is fired AFTER the transaction is committed (OnExecuted trigger).
    ///     If this fails, the checkout is NOT rolled back — it is intentionally non-fatal.
    ///     CDX will reconcile the quota data on the next sync cycle.
    ///   - The AmountToDeduct is the net transaction amount (excluding taxes if applicable).
    ///     Trainee exercise: change this to use GrossAmount and discuss the business impact.
    /// </summary>
    [DataContract]
    public sealed class UpdateEmployeeQuotaRequest : Request
    {
        public UpdateEmployeeQuotaRequest(string employeeId, int year, int month, decimal amountToDeduct)
        {
            this.EmployeeId = employeeId;
            this.Year = year;
            this.Month = month;
            this.AmountToDeduct = amountToDeduct;
        }

        [DataMember]
        public string EmployeeId { get; private set; }

        [DataMember]
        public int Year { get; private set; }

        [DataMember]
        public int Month { get; private set; }

        [DataMember]
        public decimal AmountToDeduct { get; private set; }
    }
}
