-- Why: connection health status is STATE (telemetry), not versioned configuration. It lives here — a
-- plain, NON-versioned, append-only table co-located with the connection domain in ConfigurationDb so
-- the runtime never needs a second (OpsDb) connection just to record a probe (FDW-623). Writing a probe
-- result is a plain INSERT — it never re-versions the connection aggregate (the defect this replaces).
--
-- Keyed on the connection's durable Id (ConnectionId). TenantId/VisibilityGroupId are denormalized from the connection so the row is
-- tenant-scoped by RLS (security.ConnPolicy) exactly like every other conn.* table.
CREATE TABLE conn.ConnectionHealthCheck
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,ConnectionId       UNIQUEIDENTIFIER   NOT NULL
        ,ConnectionName     VARCHAR(256)      NOT NULL
        ,Status             VARCHAR(32)        NOT NULL
        ,IsHealthy          BIT                NOT NULL
        ,ResponseTimeMs     INT                NULL
        ,ErrorMessage       VARCHAR(MAX)      NULL
        ,CheckedAt          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CheckedBy          VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,CONSTRAINT PK_ConnectionHealthCheck PRIMARY KEY CLUSTERED (RowId)
        -- Why no Foreign key: probes also cover the bootstrap connections an app declares in its
        -- configurationSchema.json, which have no conn.Connection row.
    );
GO

-- Why (ConnectionId, CheckedAt DESC): the current-status view and GetHistory both read the most recent
-- rows per connection; this index serves the latest-per-connection lookup directly.
CREATE INDEX IX_ConnectionHealthCheck_ConnectionId
    ON conn.ConnectionHealthCheck(ConnectionId, CheckedAt DESC);
GO

CREATE INDEX IX_ConnectionHealthCheck_TenantId
    ON conn.ConnectionHealthCheck(TenantId);
GO
