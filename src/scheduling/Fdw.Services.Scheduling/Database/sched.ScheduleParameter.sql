-- FDW-1108 (contract v2 section 9). The run parameters a schedule passes to its pipeline on every run, one row per
-- parameter: a name/value child of sched.ScheduleConfiguration, read and written through the schedule's
-- [ConfigurationChildTable] dictionary the way conn.HttpConnectionProperty is. Name must be a parameter the
-- pipeline declares and Value is the text the declared type parses; both are validated against the pipeline when the
-- schedule is created or updated. Value is NOT NULL: a parameter without a value is not passed at all.
CREATE TABLE sched.ScheduleParameter
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,[Name]                                VARCHAR(200)          NOT NULL
        ,Value                                 VARCHAR(4000)         NOT NULL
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
        -- FDW-4239: the Id of the schedule, which a save of the schedule keeps. Last in the table, where the in-place migration puts it.
        ,ScheduleConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_ScheduleParameter PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ScheduleParameter_IsCurrent
    ON sched.ScheduleParameter(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleParameter_IsDeleted
    ON sched.ScheduleParameter(IsDeleted);
GO

CREATE INDEX IX_ScheduleParameter_ScheduleConfigurationId
    ON sched.ScheduleParameter(ScheduleConfigurationId);
GO

CREATE UNIQUE INDEX UX_ScheduleParameter_Name_Current
    ON sched.ScheduleParameter(ScheduleConfigurationId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ScheduleParameter_TenantId
    ON sched.ScheduleParameter(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Schedule parameter: a name and value a schedule passes to its pipeline on every run', @level0type=N'SCHEMA', @level0name=N'sched', @level1type=N'TABLE', @level1name=N'ScheduleParameter';
GO

-- FDW-4239: the column holds the Id of sched.ScheduleConfiguration, not its RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'sched.ScheduleConfiguration',
    @level0type = N'SCHEMA', @level0name = N'sched',
    @level1type = N'TABLE',  @level1name = N'ScheduleParameter',
    @level2type = N'COLUMN', @level2name = N'ScheduleConfigurationId';
GO
