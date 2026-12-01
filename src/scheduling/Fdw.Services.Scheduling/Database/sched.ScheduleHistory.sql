-- FDW-4292. One row per schedule fire: the Quartz job inserts it after every fire (a scheduled fire or a catch-up fire) and GetScheduleHistory reads it back. The scheduler
-- addresses it as '<ScheduleContainerName>History' in its data store and path, which for the seeded QuartzScheduler is ScheduleHistory in the sched path of PlatformConfiguration.
-- The fields are those of ScheduleExecutionRecord (Fdw.Services.Scheduling.Execution).
-- Why no FOREIGN KEY to sched.Schedule: the row names the schedule by ScheduleName, as the record does, and a schedule that is deleted keeps its history.
-- Why Name is not unique: it is '<schedule>_<yyyyMMddHHmmss>', so two fires of one schedule in the same second share it. Id is the row's identity.
-- Why the business columns carry no DEFAULT: the record states every one of them on every insert, and a row without one is a defect to surface, not to fill.
CREATE TABLE sched.ScheduleHistory
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,Name                                  VARCHAR(250)          NOT NULL
        ,ScheduleName                          VARCHAR(200)          NOT NULL
        ,ScheduleType                          VARCHAR(50)           NULL
        ,PipelineName                          VARCHAR(200)          NOT NULL
        ,TriggerType                           VARCHAR(50)           NOT NULL
        ,[Status]                              VARCHAR(50)           NOT NULL
        ,TriggeredAt                           DATETIMEOFFSET        NOT NULL
        ,ScheduledFireTime                     DATETIMEOFFSET        NULL
        ,StartedAt                             DATETIMEOFFSET        NULL
        ,CompletedAt                           DATETIMEOFFSET        NULL
        ,DurationMs                            BIGINT                NULL
        ,NextFireTime                          DATETIMEOFFSET        NULL
        ,RetryAttempt                          INT                   NOT NULL
        ,ErrorMessage                          VARCHAR(MAX)          NULL
        -- The host and the slot the scheduler that made the fire runs on (FDW-6144): the same two facts a pipeline run states as ExecutingHost and ExecutingSlot (FDW-6519). They replace ExecutedBy, which held the machine name.
        ,ExecutingHost                         VARCHAR(200)          NULL
        ,ExecutingSlot                         VARCHAR(200)          NULL
        ,CorrelationId                         VARCHAR(200)          NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_ScheduleHistory PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ScheduleHistory_Id
    ON sched.ScheduleHistory(Id);
GO

CREATE UNIQUE INDEX UX_ScheduleHistory_Id_Current
    ON sched.ScheduleHistory(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: GetScheduleHistory filters on the schedule and ranges and orders on TriggeredAt.
CREATE INDEX IX_ScheduleHistory_ScheduleName_TriggeredAt
    ON sched.ScheduleHistory(ScheduleName, TriggeredAt);
GO

CREATE INDEX IX_ScheduleHistory_IsCurrent
    ON sched.ScheduleHistory(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleHistory_IsDeleted
    ON sched.ScheduleHistory(IsDeleted);
GO

CREATE INDEX IX_ScheduleHistory_TenantId
    ON sched.ScheduleHistory(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Schedule history: one row per schedule fire, written by the Quartz job and read by GetScheduleHistory (FDW-4292)', @level0type=N'SCHEMA', @level0name=N'sched', @level1type=N'TABLE', @level1name=N'ScheduleHistory';
GO
