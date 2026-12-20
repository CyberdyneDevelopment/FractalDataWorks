CREATE TABLE sched.QuartzSchedulerConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,SchedulerRowId         INT                NOT NULL
        ,ScheduleContainerName  VARCHAR(200)      NOT NULL
        ,DataStoreName          VARCHAR(200)      NOT NULL
        ,PathName               VARCHAR(200)      NOT NULL
        ,InstanceName           VARCHAR(200)      NOT NULL
        ,ThreadCount            INT                NOT NULL
        ,EnableClustering       BIT                NOT NULL
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_QuartzSchedulerConfiguration_Scheduler FOREIGN KEY (SchedulerRowId) REFERENCES sched.Scheduler(RowId)
        ,CONSTRAINT PK_QuartzSchedulerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_QuartzSchedulerConfiguration_IsCurrent
    ON sched.QuartzSchedulerConfiguration(IsCurrent);
GO

CREATE INDEX IX_QuartzSchedulerConfiguration_IsDeleted
    ON sched.QuartzSchedulerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_QuartzSchedulerConfiguration_SchedulerRowId_Current
    ON sched.QuartzSchedulerConfiguration(SchedulerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SchedulerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_QuartzSchedulerConfiguration_SchedulerRowId
    ON sched.QuartzSchedulerConfiguration(SchedulerRowId);
GO
