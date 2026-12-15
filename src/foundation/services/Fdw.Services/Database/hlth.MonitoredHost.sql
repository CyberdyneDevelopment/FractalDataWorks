CREATE TABLE hlth.MonitoredHost
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                      VARCHAR(200)      NOT NULL
        ,HealthMonitorId             UNIQUEIDENTIFIER   NOT NULL
        ,HealthMonitorRowId          INT                NOT NULL
        ,BaseUrl                     VARCHAR(500)      NOT NULL
        ,HealthPath                  VARCHAR(200)      NOT NULL
        -- Why: same per-row check semantics as conn.Connection — OnStartup probes during Initialize
        -- (fail loud); IntervalSeconds NULL means on-demand only (no background sampling).
        ,HealthCheckOnStartup        BIT                NOT NULL DEFAULT 0
        ,HealthCheckIntervalSeconds  INT                NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_MonitoredHost_HealthMonitor FOREIGN KEY (HealthMonitorRowId) REFERENCES hlth.HealthMonitor(RowId)
        ,CONSTRAINT PK_MonitoredHost PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by HealthMonitorRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_MonitoredHost_HealthMonitorRowId
    ON hlth.MonitoredHost(HealthMonitorRowId);
GO

CREATE INDEX IX_MonitoredHost_Id
    ON hlth.MonitoredHost(Id);
GO

CREATE UNIQUE INDEX UX_MonitoredHost_Id_Current
    ON hlth.MonitoredHost(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_MonitoredHost_Name_Current
    ON hlth.MonitoredHost([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_MonitoredHost_IsCurrent
    ON hlth.MonitoredHost(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_MonitoredHost_IsDeleted
    ON hlth.MonitoredHost(IsDeleted);
GO

CREATE INDEX IX_MonitoredHost_TenantId
    ON hlth.MonitoredHost(TenantId);
GO
