CREATE TABLE hlth.LocalHealthMonitorConfiguration
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,HealthMonitorRowId        INT                NOT NULL
        ,CheckIntervalSeconds      INT                NOT NULL
        ,HistoryRetentionMinutes   INT                NOT NULL
        ,ThroughputWindowSeconds   INT                NOT NULL
        ,TenantId                  UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_LocalHealthMonitorConfiguration_HealthMonitor FOREIGN KEY (HealthMonitorRowId) REFERENCES hlth.HealthMonitor(RowId)
        ,CONSTRAINT PK_LocalHealthMonitorConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_LocalHealthMonitorConfiguration_IsCurrent
    ON hlth.LocalHealthMonitorConfiguration(IsCurrent);
GO

CREATE INDEX IX_LocalHealthMonitorConfiguration_IsDeleted
    ON hlth.LocalHealthMonitorConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_LocalHealthMonitorConfiguration_HealthMonitorRowId_Current
    ON hlth.LocalHealthMonitorConfiguration(HealthMonitorRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by HealthMonitorRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_LocalHealthMonitorConfiguration_HealthMonitorRowId
    ON hlth.LocalHealthMonitorConfiguration(HealthMonitorRowId);
GO
