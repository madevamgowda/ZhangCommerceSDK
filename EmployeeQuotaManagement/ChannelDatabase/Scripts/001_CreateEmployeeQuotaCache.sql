-- ============================================================
-- Script  : 001_CreateEmployeeQuotaCache.sql
-- Purpose : Creates the channel DB cache table for employee
--           purchase quota data synced from HQ via CDX job GHZ7500.
-- Schema  : All custom tables MUST use the [ext] schema — never [ax] or [crt].
-- Runs    : Once per environment. Guarded by OBJECT_ID check (idempotent).
-- Grants  : DataSyncUsersRole  = CDX download session writes rows
--           UsersRole          = CRT runtime reads/writes
--           DeployExtensibilityRole = deployment account
--
-- TRAINING NOTES FOR F&O DEVELOPERS:
--   1. The [ext] schema is the only extension point for custom channel DB objects.
--      Never create objects in [ax] or [crt] — those are reserved for Microsoft.
--
--   2. RECID is mandatory for CDX download subjobs (ReplicationCounterFieldName).
--      CDX uses it as the primary key and change cursor. Without it, the CDX
--      download session will fail with a mapping error.
--
--   3. The three GRANT statements are all required:
--      - DataSyncUsersRole: the CDX async client service account
--      - UsersRole: the CRT scale unit service account
--      - DeployExtensibilityRole: used during package deployment
--
--   4. Do NOT add a REMAININGAMOUNT column here. It is a computed column in the
--      VIEW (script 002). Storing it redundantly would cause stale data if the
--      CDX sync partially updates USEDAMOUNT without recalculating the remainder.
-- ============================================================

IF (SELECT OBJECT_ID('[ext].[GHZRETAILEMPLOYEEQUOTACACHE]')) IS NULL
BEGIN
    CREATE TABLE [ext].[GHZRETAILEMPLOYEEQUOTACACHE]
    (
        [RECID]                 [bigint]        NOT NULL,
        [EMPLOYEEID]            [nvarchar](25)  NOT NULL,
        [DATAAREAID]            [nvarchar](4)   NOT NULL,
        [QUOTAYEAR]             [int]           NOT NULL,
        [QUOTAMONTH]            [int]           NOT NULL,
        [MONTHLYQUOTALIMIT]     [decimal](32,6) NOT NULL CONSTRAINT [DF_GHZQUOTA_LIMIT]   DEFAULT (500.000000),
        [USEDAMOUNT]            [decimal](32,6) NOT NULL CONSTRAINT [DF_GHZQUOTA_USED]    DEFAULT (0.000000),
        [LASTUPDATEDDATETIME]   [datetime]      NOT NULL CONSTRAINT [DF_GHZQUOTA_UPDATED] DEFAULT (GETUTCDATE()),

        CONSTRAINT [PK_EXT_GHZRETAILEMPLOYEEQUOTACACHE]
            PRIMARY KEY CLUSTERED ([RECID] ASC)
            WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF,
                  IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON)
            ON [PRIMARY],

        -- Unique constraint mirrors the HQ table index.
        -- Prevents duplicate rows if CDX runs twice before the first row is purged.
        CONSTRAINT [UQ_EXT_GHZQUOTA_EMPPERIOD]
            UNIQUE NONCLUSTERED ([EMPLOYEEID] ASC, [DATAAREAID] ASC, [QUOTAYEAR] ASC, [QUOTAMONTH] ASC)
    )
    ON [PRIMARY]
END
GO

-- Grant CDX service account permission to insert/update rows during download sessions.
GRANT SELECT, INSERT, UPDATE, DELETE
    ON OBJECT::[ext].[GHZRETAILEMPLOYEEQUOTACACHE]
    TO [DataSyncUsersRole]
GO

-- Grant CRT runtime account read/write access (used by UpdateEmployeeQuotaDataService in offline mode).
GRANT SELECT, INSERT, UPDATE, DELETE
    ON OBJECT::[ext].[GHZRETAILEMPLOYEEQUOTACACHE]
    TO [UsersRole]
GO

-- Grant deployment account (used when installer runs the scripts).
GRANT SELECT, INSERT, UPDATE, DELETE
    ON OBJECT::[ext].[GHZRETAILEMPLOYEEQUOTACACHE]
    TO [DeployExtensibilityRole]
GO
