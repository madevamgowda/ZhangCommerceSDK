-- ============================================================
-- Script  : 002_CreateViewsAndStoredProcs.sql
-- Purpose : Creates the view used by CRT for quota reads, and the
--           stored procedure used for offline quota deductions.
-- Depends : Script 001 must have run first (table must exist).
--
-- TRAINING NOTES FOR F&O DEVELOPERS:
--   VIEW  : CRT's DatabaseContext.ReadEntityAsync<T> requires a view or table
--           to query. The ColumnSet property in SqlPagedQuery maps to view columns.
--           Column names in the view MUST match the [Column("...")] attribute
--           values on the EmployeeQuotaInfo CommerceEntity class in CRT.
--
--   PROC  : Used only in offline mode when RTS is unavailable.
--           In online mode, quota writes go directly to HQ via RTS.
--           The proc uses UPSERT logic (check exists → insert or update) because
--           offline purchases may be the first transaction for an employee/period.
--
--   RECID : The offline-inserted row uses CHECKSUM(NEWID()) as a synthetic RecId.
--           When CDX next syncs, it will OVERWRITE this row with the HQ-authoritative
--           value (because CDX matches on the UniqueIdx, not RecId, during download).
--           This is acceptable — eventual consistency for quota data is by design.
-- ============================================================

-- ============================================================
-- VIEW: GHZEMPLOYEEQUOTACACHEVIEW
-- Used by: CRT GetEmployeeQuotaDataService (offline path)
-- ============================================================
IF (SELECT OBJECT_ID('[ext].[GHZEMPLOYEEQUOTACACHEVIEW]')) IS NOT NULL
    DROP VIEW [ext].[GHZEMPLOYEEQUOTACACHEVIEW]
GO

CREATE VIEW [ext].[GHZEMPLOYEEQUOTACACHEVIEW] AS
(
    SELECT
        q.[EMPLOYEEID],
        q.[DATAAREAID],
        q.[QUOTAYEAR],
        q.[QUOTAMONTH],
        q.[MONTHLYQUOTALIMIT],
        q.[USEDAMOUNT],
        -- REMAININGAMOUNT is computed here, not stored, to ensure accuracy
        q.[MONTHLYQUOTALIMIT] - q.[USEDAMOUNT] AS [REMAININGAMOUNT],
        q.[LASTUPDATEDDATETIME],
        q.[RECID]
    FROM [ext].[GHZRETAILEMPLOYEEQUOTACACHE] q
)
GO

GRANT SELECT ON OBJECT::[ext].[GHZEMPLOYEEQUOTACACHEVIEW] TO [UsersRole]
GO

GRANT SELECT ON OBJECT::[ext].[GHZEMPLOYEEQUOTACACHEVIEW] TO [DeployExtensibilityRole]
GO


-- ============================================================
-- STORED PROCEDURE: GHZUPDATEEMPLOYEEQUOTACACHE
-- Used by: CRT UpdateEmployeeQuotaDataService (offline path only)
-- Called when FeatureNotSupportedException is caught in CRT,
-- meaning the store is operating in offline/disconnected mode.
-- ============================================================
IF OBJECT_ID(N'[ext].[GHZUPDATEEMPLOYEEQUOTACACHE]', N'P') IS NOT NULL
    DROP PROCEDURE [ext].[GHZUPDATEEMPLOYEEQUOTACACHE]
GO

CREATE PROCEDURE [ext].[GHZUPDATEEMPLOYEEQUOTACACHE]
    @employeeId     NVARCHAR(25),
    @year           INT,
    @month          INT,
    @amountToDeduct DECIMAL(32,6),
    @quotaLimit     DECIMAL(32,6)
AS
BEGIN
    SET NOCOUNT ON;

    -- Resolve DataAreaId from the channel configuration.
    -- In a real multi-company deployment, pass this as a parameter.
    DECLARE @dataAreaId NVARCHAR(4);
    SELECT TOP 1 @dataAreaId = rct.INVENTLOCATIONDATAAREAID
    FROM   [ax].[RETAILCHANNELTABLE] rct
    INNER JOIN [ax].[RETAILSTORETABLE] rst ON rst.OMOPERATINGUNITID = rct.OMOPERATINGUNITID
    WHERE  rst.RECID = (SELECT TOP 1 RECID FROM [ax].[RETAILSTORETABLE]);

    SET @dataAreaId = ISNULL(@dataAreaId, '');

    IF EXISTS (
        SELECT 1
        FROM   [ext].[GHZRETAILEMPLOYEEQUOTACACHE]
        WHERE  [EMPLOYEEID] = @employeeId
          AND  [DATAAREAID] = @dataAreaId
          AND  [QUOTAYEAR]  = @year
          AND  [QUOTAMONTH] = @month
    )
    BEGIN
        -- Update existing row (accumulate used amount).
        UPDATE [ext].[GHZRETAILEMPLOYEEQUOTACACHE]
        SET    [USEDAMOUNT]          = [USEDAMOUNT] + @amountToDeduct,
               [LASTUPDATEDDATETIME] = GETUTCDATE()
        WHERE  [EMPLOYEEID] = @employeeId
          AND  [DATAAREAID] = @dataAreaId
          AND  [QUOTAYEAR]  = @year
          AND  [QUOTAMONTH] = @month;
    END
    ELSE
    BEGIN
        -- Insert a new row with a synthetic RECID.
        -- CDX will overwrite this row with the HQ-authoritative record on next sync.
        INSERT INTO [ext].[GHZRETAILEMPLOYEEQUOTACACHE]
            ([RECID], [EMPLOYEEID], [DATAAREAID], [QUOTAYEAR], [QUOTAMONTH],
             [MONTHLYQUOTALIMIT], [USEDAMOUNT], [LASTUPDATEDDATETIME])
        VALUES
            (ABS(CHECKSUM(NEWID())), @employeeId, @dataAreaId, @year, @month,
             @quotaLimit, @amountToDeduct, GETUTCDATE());
    END
END
GO

GRANT EXECUTE ON [ext].[GHZUPDATEEMPLOYEEQUOTACACHE] TO [UsersRole]
GO

GRANT EXECUTE ON [ext].[GHZUPDATEEMPLOYEEQUOTACACHE] TO [DeployExtensibilityRole]
GO
