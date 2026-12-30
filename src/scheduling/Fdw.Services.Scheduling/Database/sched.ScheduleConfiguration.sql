-- The Schedule implementation: when a schedule fires, what it runs, and how a failed run is retried.
-- Reached only through its domain row -- ScheduleRowId is the foreign key to the domain row;
-- Id is the domain row's Id (FDW-4239), which every version keeps.
--
-- Why Schedule has a single implementation: the trigger kinds (Cron, Interval, Once, Manual) are
-- discriminated by the domain row's Implementation and share these columns rather than each having a
-- table of its own -- the kind selects which of them apply. That leaves Schedule a
-- single-implementation domain, which takes the [Domain]Implementation name.
CREATE TABLE sched.ScheduleConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,ScheduleRowId       INT                NOT NULL
        -- The pipeline a schedule runs, by its logical id (FDW-1088): the scheduler relays it and the ETL
        -- resolves it by id, never by a name another tenant may share. PipelineName is the name it had when
        -- the schedule was saved, kept for display only.
        ,PipelineName        VARCHAR(200)      NULL
        ,PipelineId          UNIQUEIDENTIFIER   NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,LastRunTime         DATETIMEOFFSET     NULL
        ,NextRunTime         DATETIMEOFFSET     NULL
        ,LastRunStatus       VARCHAR(50)       NULL
        ,MaxRetries          INT                NOT NULL
        ,RetryDelaySeconds   INT                NOT NULL
        -- Why nullable, no DEFAULT (FDW-3580): a schedule states its run timeout or states none; no number is assumed by the store.
        ,TimeoutSeconds      INT                NULL
        -- The stored grant the schedule's runs act under (FDW-6144): the Id of a pipe.RunGrant, which holds the person the runs act as, what they may do while the person is away and when that ends.
        -- Null for a schedule whose runs act as no person. No foreign key: a grant is versioned (its Id repeats across versions) and lives in another schema's versioned table.
        ,RunGrantId          UNIQUEIDENTIFIER   NULL
        -- How many fires of the schedule in a row failed to start a run (FDW-6144): the one value the scheduler's recorder keeps and reports to the evaluations that judge the schedule. Stated by every write, no DEFAULT.
        ,ConsecutiveFailures INT                NOT NULL
        -- When and why an evaluation paused the schedule (FDW-6144); both null for a schedule no evaluation paused, and cleared when a person enables it again.
        ,PausedAt            DATETIMEOFFSET     NULL
        ,PausedReason        VARCHAR(2000)      NULL
        ,TimeZoneId          VARCHAR(100)      NOT NULL
        -- What the scheduler does with a cron fire time that passed while it was down (FDW-3788): the name of a MissedFireRules option, Skip or FireOnce.
        -- Required, with no default: a schedule states it.
        ,MissedFireRule      VARCHAR(50)       NOT NULL
        ,CronExpression      VARCHAR(255)      NULL
        ,IntervalSeconds     INT                NULL
        ,OneTimeDateTime     DATETIMEOFFSET     NULL
        ,EventName           VARCHAR(200)      NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Last, so that adding it to a table under row security changes the table in place.
        -- The platform's Http connection the schedule's fires are sent to: the host that runs its pipeline. Null sends them over the scheduler host's PipelineJobDispatch connection.
        ,DispatchConnectionName VARCHAR(200)   NULL
        ,CONSTRAINT FK_ScheduleConfiguration_Schedule FOREIGN KEY (ScheduleRowId) REFERENCES sched.Schedule(RowId)
        ,CONSTRAINT PK_ScheduleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by ScheduleRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ScheduleConfiguration_ScheduleRowId
    ON sched.ScheduleConfiguration(ScheduleRowId);
GO

CREATE INDEX IX_ScheduleConfiguration_Id ON sched.ScheduleConfiguration(Id);
GO

-- FDW-4239: one current version of a schedule per Id, which is what the rows that hold the schedule's Id join to.
CREATE UNIQUE INDEX UX_ScheduleConfiguration_Id_Current ON sched.ScheduleConfiguration(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleConfiguration_IsCurrent ON sched.ScheduleConfiguration(IsCurrent) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleConfiguration_IsDeleted ON sched.ScheduleConfiguration(IsDeleted);
GO

CREATE INDEX IX_ScheduleConfiguration_TenantId ON sched.ScheduleConfiguration(TenantId);
GO

CREATE INDEX IX_ScheduleConfiguration_IsEnabled ON sched.ScheduleConfiguration(IsEnabled);
GO

CREATE INDEX IX_ScheduleConfiguration_NextRunTime ON sched.ScheduleConfiguration(NextRunTime);
GO
