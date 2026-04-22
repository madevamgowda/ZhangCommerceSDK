namespace GHZ.EmployeeQuotaManagement.CommerceRuntime.Entities
{
    using System.Runtime.Serialization;
    using Microsoft.Dynamics.Commerce.Runtime.ComponentModel.DataAnnotations;
    using Microsoft.Dynamics.Commerce.Runtime.DataModel;

    /// <summary>
    /// Represents the monthly purchase quota status for a store employee.
    /// Extends CommerceEntity so it can be hydrated directly from a DatabaseContext
    /// query result via ReadEntityAsync&lt;EmployeeQuotaInfo&gt;.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - CommerceEntity maps database column names (via [Column] attribute) to
    ///     C# properties using an internal dictionary accessor (this[columnName]).
    ///     This is why properties have two forms: a [Column] attribute and a
    ///     getter/setter that uses this[...].
    ///   - The entity name passed to the base constructor ("EmployeeQuotaInfo") is
    ///     used by the CRT serialization framework.
    ///   - IsOfflineCache is a runtime flag NOT stored in the DB. It tells the POS
    ///     whether the quota data came from HQ (authoritative) or channel DB (cached).
    ///     The POS can use this to show a subtle "offline data" indicator to the cashier.
    /// </summary>
    [DataContract]
    public class EmployeeQuotaInfo : CommerceEntity
    {
        private const string EmployeeIdColumn       = "EMPLOYEEID";
        private const string DataAreaIdColumn       = "DATAAREAID";
        private const string QuotaYearColumn        = "QUOTAYEAR";
        private const string QuotaMonthColumn       = "QUOTAMONTH";
        private const string MonthlyLimitColumn     = "MONTHLYQUOTALIMIT";
        private const string UsedAmountColumn       = "USEDAMOUNT";
        private const string RemainingAmountColumn  = "REMAININGAMOUNT";

        public EmployeeQuotaInfo() : base("EmployeeQuotaInfo") { }

        [DataMember]
        [Column(EmployeeIdColumn)]
        public string EmployeeId
        {
            get { return (string)this[EmployeeIdColumn]; }
            set { this[EmployeeIdColumn] = value; }
        }

        [DataMember]
        [Column(DataAreaIdColumn)]
        public string DataAreaId
        {
            get { return (string)this[DataAreaIdColumn]; }
            set { this[DataAreaIdColumn] = value; }
        }

        [DataMember]
        [Column(QuotaYearColumn)]
        public int QuotaYear
        {
            get { return (int)(this[QuotaYearColumn] ?? 0); }
            set { this[QuotaYearColumn] = value; }
        }

        [DataMember]
        [Column(QuotaMonthColumn)]
        public int QuotaMonth
        {
            get { return (int)(this[QuotaMonthColumn] ?? 0); }
            set { this[QuotaMonthColumn] = value; }
        }

        [DataMember]
        [Column(MonthlyLimitColumn)]
        public decimal MonthlyQuotaLimit
        {
            get { return (decimal)(this[MonthlyLimitColumn] ?? 0m); }
            set { this[MonthlyLimitColumn] = value; }
        }

        [DataMember]
        [Column(UsedAmountColumn)]
        public decimal UsedAmount
        {
            get { return (decimal)(this[UsedAmountColumn] ?? 0m); }
            set { this[UsedAmountColumn] = value; }
        }

        [DataMember]
        [Column(RemainingAmountColumn)]
        public decimal RemainingAmount
        {
            get { return (decimal)(this[RemainingAmountColumn] ?? 0m); }
            set { this[RemainingAmountColumn] = value; }
        }

        /// <summary>
        /// True when the quota was retrieved from the channel DB cache (offline mode).
        /// False when fetched directly from HQ via real-time service (online mode).
        /// Not persisted to the database — set at runtime by the request handler.
        /// </summary>
        [DataMember]
        public bool IsOfflineCache { get; set; }
    }
}
