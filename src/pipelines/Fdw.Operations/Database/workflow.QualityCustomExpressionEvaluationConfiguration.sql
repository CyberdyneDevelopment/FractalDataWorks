-- The QualityCustomExpression evaluation type (FDW-9497), the quality rule type CustomExpression: A rule stated as an expression; FDW cannot judge one yet, so each check answers NotJudged (ExpressionNotSupported).
-- It judges a DataSetRead and attaches at a data set (data.DataSetEvaluation); its rules hang from the domain row. The 1.8.0 quality rules of type CustomExpression
-- (quality.QualityRule and quality.QualityRuleConfiguration) move here in scripts/migrations/FDW-9492-quality.sql.
CREATE TABLE workflow.QualityCustomExpressionEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,Severity            VARCHAR(32)        NOT NULL
        ,Expression          VARCHAR(MAX)       NOT NULL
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
        ,CONSTRAINT FK_QualityCustomExpressionEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_QualityCustomExpressionEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_QualityCustomExpressionEvaluationConfiguration_Id
    ON workflow.QualityCustomExpressionEvaluationConfiguration(Id);
GO

CREATE INDEX IX_QualityCustomExpressionEvaluationConfiguration_IsCurrent
    ON workflow.QualityCustomExpressionEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_QualityCustomExpressionEvaluationConfiguration_IsDeleted
    ON workflow.QualityCustomExpressionEvaluationConfiguration(IsDeleted);
GO

CREATE INDEX IX_QualityCustomExpressionEvaluationConfiguration_EvaluationRowId
    ON workflow.QualityCustomExpressionEvaluationConfiguration(EvaluationRowId);
GO

CREATE INDEX IX_QualityCustomExpressionEvaluationConfiguration_TenantId
    ON workflow.QualityCustomExpressionEvaluationConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The QualityCustomExpression evaluation type: A rule stated as an expression; FDW cannot judge one yet, so each check answers NotJudged (ExpressionNotSupported).',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'QualityCustomExpressionEvaluationConfiguration';
GO
