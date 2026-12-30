CREATE TABLE sched.Scheduler
    (
         RowId                         INT IDENTITY(1,1) NOT NULL
        ,Id                            UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                        VARCHAR(100)      NOT NULL
        ,Domain                        VARCHAR(100)      NOT NULL
        ,Implementation                VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                     BIT                NOT NULL DEFAULT 1
        ,IsDeleted                     BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                 DATETIMEOFFSET     NULL
        ,CreateDate                    DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                    DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Scheduler PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Scheduler_Id
    ON sched.Scheduler(Id);
GO

CREATE INDEX IX_Scheduler_IsCurrent
    ON sched.Scheduler(IsCurrent);
GO

CREATE UNIQUE INDEX UX_Scheduler_Id_Current
    ON sched.Scheduler(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Scheduler_Name_Current
    ON sched.Scheduler([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Scheduler_TenantId
    ON sched.Scheduler(TenantId);
GO
