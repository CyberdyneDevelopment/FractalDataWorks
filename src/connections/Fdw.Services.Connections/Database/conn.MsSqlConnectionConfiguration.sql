CREATE TABLE conn.MsSqlConnectionConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId                            INT IDENTITY(1,1) NOT NULL
        ,ConnectionRowId                  INT   NOT NULL
        ,Server                           VARCHAR(200)      NOT NULL
        ,[Database]                       VARCHAR(200)      NOT NULL
        ,Port                             INT                NOT NULL
        ,InstanceName                     VARCHAR(200)      NULL
        -- Why nullable, no DEFAULT (FDW-3284): null means "this connection states no command timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,CommandTimeoutSeconds            INT                NULL
        -- Why NOT NULL with no DEFAULT (FDW-1152): the most rows an insert runs serially before it takes the connection's bulk
        -- route (SqlBulkCopy) is stated in the connection's configuration, never assumed. A connection that leaves it at 0 is
        -- refused when it is created, naming it.
        ,MaxSerialInsert                  INT                NOT NULL
        -- Why nullable, no DEFAULT (FDW-4267): the most parameters a statement of this connection carries for a key list before the key list goes to a temporary
        -- table the statement joins on. Null means "this connection states none": the default is declared on the connection type's service type option. No number
        -- is assumed by the store.
        ,MaxParametersBeforeTempTable        INT                NULL
        -- Why nullable, no DEFAULT (FDW-3580): null means "this connection states no connect timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,ConnectionTimeoutSeconds         INT                NULL
        -- Why nullable, no DEFAULT (FDW-4931): null means "this connection states no probe timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. Its own short bound for the health probe's SELECT 1. No number is assumed by the store.
        ,ProbeTimeoutSeconds              INT                NULL
        -- Why nullable, no DEFAULT (FDW-4931): null means "this connection states no timeout for its separate session context batch", and the
        -- default its connection type declares gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,SessionContextApplyTimeoutSeconds INT               NULL
        -- Why nullable, no DEFAULT (FDW-4959): null means "this connection states no bulk copy batch size", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,BulkCopyBatchSize                INT                NULL
        -- Why nullable, no DEFAULT (FDW-4959): null means "this connection states no bulk copy timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. Its own bound: a bulk copy runs far longer than one command.
        ,BulkCopyTimeoutSeconds           INT                NULL
        -- Why nullable, no DEFAULT (FDW-4959): null means "this connection states no choice on a bulk copy table lock", and the default its connection
        -- type declares gives it one (FDW-4904), which a host changes at registration.
        ,BulkCopyTableLock                BIT                NULL
        ,DefaultSchema                    VARCHAR(128)      NOT NULL
        ,TrustServerCertificate           BIT                NOT NULL
        ,Encrypt                          BIT                NOT NULL
        ,EnableConnectionPooling          BIT                NOT NULL
        ,MinPoolSize                      INT                NOT NULL
        ,MaxPoolSize                      INT                NOT NULL
        ,EnableMultipleActiveResultSets   BIT                NOT NULL
        ,ApplicationName                  VARCHAR(128)      NULL
        ,AutoDiscoverSchema               BIT                NOT NULL
        ,LastSchemaImportDate             DATETIMEOFFSET     NULL
        ,AuthenticationType               VARCHAR(100)       NOT NULL
        -- Why nullable, no DEFAULT: null means "use the framework-shipped Default policy",
        -- resolved by the application (DefaultValuePolicy ?? "Default") against
        -- DefaultValues.ByName("MsSql"), never assumed by the store itself.
        ,DefaultValuePolicy               VARCHAR(100)       NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                        BIT                NOT NULL DEFAULT 1
        ,IsDeleted                        BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                    DATETIMEOFFSET     NULL
        ,CreateDate                       DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                       DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Why here, not on conn.Connection (FDW-805): a domain row carries identity only.
        -- IConnectionImplementationConfiguration reads these from the composed implementation, so the
        -- opt-in has to live where every connection type keeps its own payload, duplicated identically
        -- across all five typed bodies since the semantics are the same for each.
        ,SchemaDiscovery                  VARCHAR(100)       NOT NULL
        ,HealthCheckEnabled               BIT                NOT NULL
        ,HealthCheckOnStartup             BIT                NOT NULL
        ,HealthCheckIntervalSeconds       INT                NULL
        ,CONSTRAINT FK_MsSqlConnectionConfiguration_Connection FOREIGN KEY (ConnectionRowId) REFERENCES conn.[Connection](RowId)
        ,CONSTRAINT PK_MsSqlConnectionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_MsSqlConnectionConfiguration_IsCurrent
    ON conn.MsSqlConnectionConfiguration(IsCurrent);
GO

CREATE INDEX IX_MsSqlConnectionConfiguration_IsDeleted
    ON conn.MsSqlConnectionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_MsSqlConnectionConfiguration_ConnectionRowId_Current
    ON conn.MsSqlConnectionConfiguration(ConnectionRowId)
    WHERE IsCurrent = 1;
GO

-- Why: this child is keyed by ConnectionRowId (the connection's own Id lives on conn.Connection; this table states none).
-- A save retires the row it replaces and adds a new one, so the unique index above is filtered on IsCurrent: one current row per connection.
CREATE INDEX IX_MsSqlConnectionConfiguration_TenantId
    ON conn.MsSqlConnectionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_MsSqlConnectionConfiguration_ConnectionRowId
    ON conn.MsSqlConnectionConfiguration(ConnectionRowId);
GO
