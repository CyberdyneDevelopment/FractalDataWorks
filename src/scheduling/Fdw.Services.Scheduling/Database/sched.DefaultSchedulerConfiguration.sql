CREATE TABLE sched.DefaultSchedulerConfiguration
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER   NOT NULL
        ,SchedulerRowId         INT                NOT NULL
        ,ScheduleContainerName  VARCHAR(200)      NOT NULL
        ,DataStoreName          VARCHAR(200)      NOT NULL
        ,PathName               VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT FK_DefaultSchedulerConfiguration_Scheduler FOREIGN KEY (SchedulerRowId) REFERENCES sched.Scheduler(RowId)
        ,CONSTRAINT PK_DefaultSchedulerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DefaultSchedulerConfiguration_Id
    ON sched.DefaultSchedulerConfiguration(Id);
GO

CREATE INDEX IX_DefaultSchedulerConfiguration_IsCurrent
    ON sched.DefaultSchedulerConfiguration(IsCurrent);
GO

CREATE INDEX IX_DefaultSchedulerConfiguration_IsDeleted
    ON sched.DefaultSchedulerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DefaultSchedulerConfiguration_SchedulerRowId_Current
    ON sched.DefaultSchedulerConfiguration(SchedulerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SchedulerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DefaultSchedulerConfiguration_SchedulerRowId
    ON sched.DefaultSchedulerConfiguration(SchedulerRowId);
GO
