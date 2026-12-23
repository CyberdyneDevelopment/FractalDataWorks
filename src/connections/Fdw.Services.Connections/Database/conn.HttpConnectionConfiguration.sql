CREATE TABLE conn.HttpConnectionConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId              INT IDENTITY(1,1) NOT NULL
        ,ConnectionRowId    INT   NOT NULL
        ,BaseUrl            VARCHAR(500)      NULL
        ,Protocol           VARCHAR(50)       NOT NULL
        -- How the remote pages (FDW-4938): an HttpPagingStyles option name. NULL means the connection states none, and a paged or streamed
        -- read of it is refused, naming it; there is no default style. The style's own settings live in conn.HttpConnectionProperty.
        ,PagingStyle        VARCHAR(50)        NULL
        ,TimeoutSeconds     INT                NULL
        ,ContentType        VARCHAR(200)      NULL
        ,AuthenticationType VARCHAR(50)        NOT NULL
        ,UseMtls            BIT                NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Why here, not on conn.Connection (FDW-805): a domain row carries identity only.
        -- IConnectionImplementationConfiguration reads these from the composed implementation, so the
        -- opt-in has to live where every connection type keeps its own payload, duplicated identically
        -- across all five typed bodies since the semantics are the same for each.
        ,SchemaDiscovery    VARCHAR(100)       NOT NULL
        ,HealthCheckEnabled BIT                NOT NULL
        ,HealthCheckOnStartup BIT              NOT NULL
        ,HealthCheckIntervalSeconds INT        NULL
        ,CONSTRAINT FK_HttpConnectionConfiguration_Connection FOREIGN KEY (ConnectionRowId) REFERENCES conn.[Connection](RowId)
        ,CONSTRAINT PK_HttpConnectionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HttpConnectionConfiguration_IsCurrent
    ON conn.HttpConnectionConfiguration(IsCurrent);
GO

CREATE INDEX IX_HttpConnectionConfiguration_IsDeleted
    ON conn.HttpConnectionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HttpConnectionConfiguration_ConnectionRowId_Current
    ON conn.HttpConnectionConfiguration(ConnectionRowId)
    WHERE IsCurrent = 1;
GO

-- Why: filtered on IsCurrent so version-on-write can retain the logical Id across versions —
-- an unfiltered UNIQUE(Id) makes the superseded row collide with its own replacement.
-- Why: unfiltered companion to UX_HttpConnectionConfiguration_Id_Current, mirroring conn.Connection's pair. The
-- filtered unique index covers only current rows, so point-in-time reads (GetAsOf) that look
-- up a logical Id across versions need this one.
CREATE INDEX IX_HttpConnectionConfiguration_TenantId
    ON conn.HttpConnectionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectionConfiguration_ConnectionRowId
    ON conn.HttpConnectionConfiguration(ConnectionRowId);
GO
