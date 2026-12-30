CREATE TABLE agent.AnthropicLanguageModelConfigurationReasoningEffort
    (
         RowId                           INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation configuration class minus "Configuration":
        -- AnthropicLanguageModelConfiguration -> AnthropicLanguageModelRowId.
        ,AnthropicLanguageModelRowId     INT                NOT NULL
        ,[Name]                          VARCHAR(100)       NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_AnthropicLanguageModelConfigurationReasoningEffort_AnthropicLanguageModelConfiguration FOREIGN KEY (AnthropicLanguageModelRowId) REFERENCES agent.AnthropicLanguageModelConfiguration(RowId)
        ,CONSTRAINT PK_AnthropicLanguageModelConfigurationReasoningEffort PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_AnthropicLanguageModelConfigurationReasoningEffort_Name_NotBlank CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
    );
GO

CREATE INDEX IX_AnthropicLanguageModelConfigurationReasoningEffort_AnthropicLanguageModelRowId
    ON agent.AnthropicLanguageModelConfigurationReasoningEffort(AnthropicLanguageModelRowId);
GO

CREATE UNIQUE INDEX UX_AnthropicLanguageModelConfigurationReasoningEffort_Owner_Name_Current
    ON agent.AnthropicLanguageModelConfigurationReasoningEffort(AnthropicLanguageModelRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_AnthropicLanguageModelConfigurationReasoningEffort_TenantId
    ON agent.AnthropicLanguageModelConfigurationReasoningEffort(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'One reasoning effort an Anthropic language model takes: a row per option of the ReasoningEfforts collection (None, Low, Medium, High, ExtraHigh). A request stating an effort the model''s rows do not list is refused before any call. A model that cannot run without thinking does not list None.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the owning agent.AnthropicLanguageModelConfiguration(RowId).',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'AnthropicLanguageModelRowId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of an option of the ReasoningEfforts collection. The row validator refuses a name that is not one.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'Name';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this row belongs to.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this row. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this row has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfigurationReasoningEffort',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
