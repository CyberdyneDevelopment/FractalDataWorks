-- The QualityNullPercentageBelow evaluation type (FDW-9497), the quality rule type NullPercentageBelow: The share of rows whose field is null, in percent, must be at most MaxPercentage.
-- It judges a DataSetRead and attaches at a data set (data.DataSetEvaluation); its rules hang from the domain row. The 1.8.0 quality rules of type NullPercentageBelow
-- (quality.QualityRule and quality.QualityRuleConfiguration) move here in scripts/migrations/FDW-9492-quality.sql.
CREATE TABLE workflow.QualityNullPercentageBelowEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,Severity            VARCHAR(32)        NOT NULL
        ,FieldName           VARCHAR(200)       NOT NULL
        ,MaxPercentage       FLOAT              NOT NULL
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
        ,CONSTRAINT FK_QualityNullPercentageBelowEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_QualityNullPercentageBelowEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_QualityNullPercentageBelowEvaluationConfiguration_Id
    ON workflow.QualityNullPercentageBelowEvaluationConfiguration(Id);
GO

CREATE INDEX IX_QualityNullPercentageBelowEvaluationConfiguration_IsCurrent
    ON workflow.QualityNullPercentageBelowEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_QualityNullPercentageBelowEvaluationConfiguration_IsDeleted
    ON workflow.QualityNullPercentageBelowEvaluationConfiguration(IsDeleted);
GO

CREATE INDEX IX_QualityNullPercentageBelowEvaluationConfiguration_EvaluationRowId
    ON workflow.QualityNullPercentageBelowEvaluationConfiguration(EvaluationRowId);
GO

CREATE INDEX IX_QualityNullPercentageBelowEvaluationConfiguration_TenantId
    ON workflow.QualityNullPercentageBelowEvaluationConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The QualityNullPercentageBelow evaluation type: The share of rows whose field is null, in percent, must be at most MaxPercentage.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'QualityNullPercentageBelowEvaluationConfiguration';
GO
