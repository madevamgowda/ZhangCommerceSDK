namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Messages
{
    using System.Runtime.Serialization;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;

    /// <summary>
    /// Request to retrieve the current monthly quota status for an employee.
    /// Handled by GetEmployeeQuotaDataService which tries HQ (RTS) first,
    /// then falls back to the channel DB cache if the store is offline.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - Every CRT operation requires a Request/Response pair.
    ///     Think of Request as an AIF service contract and Response as the return type.
    ///   - Requests flow: POS → REST → Controller → CRT handler → Response → POS.
    ///   - Properties are immutable (private set) after construction.
    ///     This prevents accidental mutation as the request passes through the pipeline.
    /// </summary>
    [DataContract]
    public sealed class GetEmployeeQuotaRequest : Request
    {
        public GetEmployeeQuotaRequest(string employeeId, int year, int month)
        {
            this.EmployeeId = employeeId;
            this.Year = year;
            this.Month = month;
        }

        [DataMember]
        public string EmployeeId { get; private set; }

        [DataMember]
        public int Year { get; private set; }

        [DataMember]
        public int Month { get; private set; }
    }
}
