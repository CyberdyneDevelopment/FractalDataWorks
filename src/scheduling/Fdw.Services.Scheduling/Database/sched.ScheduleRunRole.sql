-- FDW-1161. One row per role a schedule's runs act with. A cascade child of sched.ScheduleConfiguration, like
-- sched.ScheduleParameter, but a typed row of its own (Id and RoleName) rather than a name/value pair: the schedule records the
-- roles its creator named when it was created or last changed, and every fire acts with exactly these roles. The roles belong
-- to the run, not to the pipeline, so a pipeline records none of its own.
-- Why the role's NAME and not its Id: runs and callers speak of roles by name, and a role that is renamed or deleted stops
-- resolving, which refuses the fire naming it rather than running with less than the creator chose.
-- Why no FOREIGN KEY on RoleName: the role catalogue is a configuration domain read through the gateway, and what a missing
-- role means is decided when the run starts, loudly, not by a constraint that would block deleting a role in use.
CREATE TABLE sched.ScheduleRunRole
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,RoleName                              VARCHAR(200)          NOT NULL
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
        ,CONSTRAINT PK_ScheduleRunRole PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ScheduleRunRole_Id
    ON sched.ScheduleRunRole(Id);
GO

CREATE INDEX IX_ScheduleRunRole_IsCurrent
    ON sched.ScheduleRunRole(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleRunRole_IsDeleted
    ON sched.ScheduleRunRole(IsDeleted);
GO

CREATE INDEX IX_ScheduleRunRole_ScheduleConfigurationId
    ON sched.ScheduleRunRole(ScheduleConfigurationId);
GO

CREATE UNIQUE INDEX UX_ScheduleRunRole_Id_Current
    ON sched.ScheduleRunRole(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_ScheduleRunRole_RoleName_Current
    ON sched.ScheduleRunRole(ScheduleConfigurationId, RoleName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ScheduleRunRole_TenantId
    ON sched.ScheduleRunRole(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Schedule run role: a role the schedule''s runs act with, named by the schedule''s creator (FDW-1161)', @level0type=N'SCHEMA', @level0name=N'sched', @level1type=N'TABLE', @level1name=N'ScheduleRunRole';
GO

-- FDW-4239: the column holds the Id of sched.ScheduleConfiguration, not its RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'sched.ScheduleConfiguration',
    @level0type = N'SCHEMA', @level0name = N'sched',
    @level1type = N'TABLE',  @level1name = N'ScheduleRunRole',
    @level2type = N'COLUMN', @level2name = N'ScheduleConfigurationId';
GO
