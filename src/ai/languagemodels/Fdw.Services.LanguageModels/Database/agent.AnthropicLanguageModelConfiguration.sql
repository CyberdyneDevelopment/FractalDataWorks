CREATE TABLE agent.AnthropicLanguageModelConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,LanguageModelRowId  INT                NOT NULL
        -- Why NOT NULL with a non-empty check and no DEFAULT: the model id is a setting the row must state. A row without one is refused here and by the
        -- row validator; no model is assumed in its place.
        ,ModelId             VARCHAR(200)       NOT NULL
        -- Why names and not values: these are the names the key is asked for by (secret manager, then secret). The key itself is never in this database.
        ,SecretManagerName   VARCHAR(200)       NOT NULL
        ,ApiKeySecretName    VARCHAR(200)       NOT NULL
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
        ,CONSTRAINT FK_AnthropicLanguageModelConfiguration_LanguageModel FOREIGN KEY (LanguageModelRowId) REFERENCES agent.LanguageModel(RowId)
        ,CONSTRAINT PK_AnthropicLanguageModelConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_AnthropicLanguageModelConfiguration_ModelId_NotBlank CHECK (LEN(LTRIM(RTRIM(ModelId))) > 0)
        ,CONSTRAINT CK_AnthropicLanguageModelConfiguration_SecretManagerName_NotBlank CHECK (LEN(LTRIM(RTRIM(SecretManagerName))) > 0)
        ,CONSTRAINT CK_AnthropicLanguageModelConfiguration_ApiKeySecretName_NotBlank CHECK (LEN(LTRIM(RTRIM(ApiKeySecretName))) > 0)
    );
GO

CREATE INDEX IX_AnthropicLanguageModelConfiguration_IsCurrent
    ON agent.AnthropicLanguageModelConfiguration(IsCurrent);
GO

CREATE INDEX IX_AnthropicLanguageModelConfiguration_IsDeleted
    ON agent.AnthropicLanguageModelConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_AnthropicLanguageModelConfiguration_LanguageModelRowId_Current
    ON agent.AnthropicLanguageModelConfiguration(LanguageModelRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_AnthropicLanguageModelConfiguration_TenantId
    ON agent.AnthropicLanguageModelConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by LanguageModelRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AnthropicLanguageModelConfiguration_LanguageModelRowId
    ON agent.AnthropicLanguageModelConfiguration(LanguageModelRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Implementation row of the Anthropic language model: the model id, the secret manager and the secret name the API key is read by. What the model carries (its capabilities and the reasoning efforts it takes) is the child rows of the two tables that name this one. Joins its domain row in agent.LanguageModel.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the domain row agent.LanguageModel(RowId). Version-on-write: joins the specific domain version that was current when this row was written.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'LanguageModelRowId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'The id Anthropic knows the model by (for example claude-sonnet-5-5). Required: no model is assumed when it is blank.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModelId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the secret manager (sec.SecretManager.Name) that holds the API key. Required.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'SecretManagerName';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name the API key is kept under in the secret manager. The key itself is never stored here. Required.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'ApiKeySecretName';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this row belongs to.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this row. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this row has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AnthropicLanguageModelConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
