-- The DisablePipeline policy type (FDW-9493): disables the pipeline the subject belongs to. It has no settings of its own.
CREATE TABLE workflow.DisablePipelinePolicyConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,PolicyRowId         INT                NOT NULL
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
        ,CONSTRAINT FK_DisablePipelinePolicyConfiguration_Policy FOREIGN KEY (PolicyRowId) REFERENCES workflow.Policy(RowId)
        ,CONSTRAINT PK_DisablePipelinePolicyConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DisablePipelinePolicyConfiguration_Id
    ON workflow.DisablePipelinePolicyConfiguration(Id);
GO

CREATE INDEX IX_DisablePipelinePolicyConfiguration_IsCurrent
    ON workflow.DisablePipelinePolicyConfiguration(IsCurrent);
GO

CREATE INDEX IX_DisablePipelinePolicyConfiguration_IsDeleted
    ON workflow.DisablePipelinePolicyConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DisablePipelinePolicyConfiguration_PolicyRowId_Current
    ON workflow.DisablePipelinePolicyConfiguration(PolicyRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DisablePipelinePolicyConfiguration_TenantId
    ON workflow.DisablePipelinePolicyConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PolicyRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DisablePipelinePolicyConfiguration_PolicyRowId
    ON workflow.DisablePipelinePolicyConfiguration(PolicyRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DisablePipeline policy type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'DisablePipelinePolicyConfiguration';
GO
