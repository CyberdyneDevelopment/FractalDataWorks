-- FDW-1884. One row per role a webhook trigger's runs act with. A cascade child of pipe.WebhookTriggerConfiguration, a typed row of its own (Id and RoleName), like sched.ScheduleRunRole: the trigger records the roles its creator named when it was created or last changed, and every call acts with exactly these roles, judged the way a schedule's are (a run with no person behind it).
-- Why the role's NAME and not its Id: runs and callers speak of roles by name, and a role that is renamed or deleted stops resolving, which refuses the call naming it rather than running with less than the creator chose.
-- Why no FOREIGN KEY on RoleName: the role catalogue is a configuration domain read through the gateway, and what a missing role means is decided when the run starts, loudly, not by a constraint.
CREATE TABLE pipe.WebhookTriggerRunRole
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
        -- FDW-4239: the Id of the webhook trigger, which a save of the trigger keeps. Last in the table, where the in-place migration puts it.
        ,WebhookTriggerConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WebhookTriggerRunRole PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WebhookTriggerRunRole_Id
    ON pipe.WebhookTriggerRunRole(Id);
GO

CREATE INDEX IX_WebhookTriggerRunRole_IsCurrent
    ON pipe.WebhookTriggerRunRole(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WebhookTriggerRunRole_IsDeleted
    ON pipe.WebhookTriggerRunRole(IsDeleted);
GO

CREATE INDEX IX_WebhookTriggerRunRole_WebhookTriggerConfigurationId
    ON pipe.WebhookTriggerRunRole(WebhookTriggerConfigurationId);
GO

CREATE UNIQUE INDEX UX_WebhookTriggerRunRole_Id_Current
    ON pipe.WebhookTriggerRunRole(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_WebhookTriggerRunRole_RoleName_Current
    ON pipe.WebhookTriggerRunRole(WebhookTriggerConfigurationId, RoleName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WebhookTriggerRunRole_TenantId
    ON pipe.WebhookTriggerRunRole(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A role a webhook trigger''s runs act with, named by the trigger''s creator (FDW-1884).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'WebhookTriggerRunRole';
GO

-- FDW-4239: the column holds the Id of pipe.WebhookTriggerConfiguration, not its RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'pipe.WebhookTriggerConfiguration',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'WebhookTriggerRunRole',
    @level2type = N'COLUMN', @level2name = N'WebhookTriggerConfigurationId';
GO
