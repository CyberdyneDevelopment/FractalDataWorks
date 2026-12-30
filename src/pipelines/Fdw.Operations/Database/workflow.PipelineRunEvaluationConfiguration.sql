-- The PipelineRun evaluation type (FDW-9496): how a pipeline's runs have been ending, the runs in a row that ended with an outcome the evaluation counts. It takes the place
-- of the 1.8.0 type of the same name, whose CountedOutcomes parameter rows become rows of workflow.PipelineRunEvaluationOutcome. It attaches at a pipeline; its rules hang from
-- the domain row.
CREATE TABLE workflow.PipelineRunEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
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
        ,CONSTRAINT FK_PipelineRunEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_PipelineRunEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_PipelineRunEvaluationConfiguration_Id
    ON workflow.PipelineRunEvaluationConfiguration(Id);
GO

CREATE INDEX IX_PipelineRunEvaluationConfiguration_IsCurrent
    ON workflow.PipelineRunEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_PipelineRunEvaluationConfiguration_IsDeleted
    ON workflow.PipelineRunEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_PipelineRunEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.PipelineRunEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineRunEvaluationConfiguration_TenantId
    ON workflow.PipelineRunEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineRunEvaluationConfiguration_EvaluationRowId
    ON workflow.PipelineRunEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The PipelineRun evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'PipelineRunEvaluationConfiguration';
GO
