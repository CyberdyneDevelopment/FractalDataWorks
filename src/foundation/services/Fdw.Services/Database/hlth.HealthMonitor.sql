CREATE TABLE hlth.HealthMonitor
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,Id                        UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                    VARCHAR(100)      NOT NULL
        ,Domain                    VARCHAR(100)      NOT NULL
        ,Implementation            VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_HealthMonitor PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HealthMonitor_Id
    ON hlth.HealthMonitor(Id);
GO

CREATE UNIQUE INDEX UX_HealthMonitor_Id_Current
    ON hlth.HealthMonitor(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_HealthMonitor_IsCurrent
    ON hlth.HealthMonitor(IsCurrent);
GO

CREATE INDEX IX_HealthMonitor_IsDeleted
    ON hlth.HealthMonitor(IsDeleted);
GO

CREATE INDEX IX_HealthMonitor_TenantId
    ON hlth.HealthMonitor(TenantId);
GO

CREATE UNIQUE INDEX UX_HealthMonitor_Name_Current
    ON hlth.HealthMonitor([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
