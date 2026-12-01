CREATE TABLE agent.LanguageModel
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_LanguageModel PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_LanguageModel_Id
    ON agent.LanguageModel(Id);
GO

CREATE INDEX IX_LanguageModel_IsCurrent
    ON agent.LanguageModel(IsCurrent);
GO

CREATE INDEX IX_LanguageModel_IsDeleted
    ON agent.LanguageModel(IsDeleted);
GO

CREATE INDEX IX_LanguageModel_Implementation
    ON agent.LanguageModel(Implementation);
GO

CREATE UNIQUE INDEX UX_LanguageModel_Id_Current
    ON agent.LanguageModel(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_LanguageModel_Name_Current
    ON agent.LanguageModel([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_LanguageModel_TenantId
    ON agent.LanguageModel(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Language model domain rows: one named, configured language model (its text, if it has one, is a row of catalog.Description, never a column here). A consumer resolves a model by name and asks it for replies; which provider serves it, and every setting that provider needs, is on the implementation row that joins this one.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via newsequentialid().',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Durable logical identity of this language model. Stable across versions; minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Unique human-readable name of this language model; consumers resolve the model by it.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'Name';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Discriminator for the implementation row. Matches the option name a provider package registers in the LanguageModelTypes service type collection (for example Anthropic).',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'Implementation';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this language model belongs to. NULL for global/system services.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this language model. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version of this language model record; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this language model has been deleted and should not be visible to the application.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated from an external store.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'LanguageModel',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
