-- The QualityMatchesPattern evaluation type (FDW-9497), the quality rule type MatchesPattern: Rows whose field does not match the pattern break the check; a match that takes longer than MatchTimeoutMs, or the type's own limit when it is null, is not judged.
-- It judges a DataSetRead and attaches at a data set (data.DataSetEvaluation); its rules hang from the domain row. The 1.8.0 quality rules of type MatchesPattern
-- (quality.QualityRule and quality.QualityRuleConfiguration) move here in scripts/migrations/FDW-9492-quality.sql.
CREATE TABLE workflow.QualityMatchesPatternEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,Severity            VARCHAR(32)        NOT NULL
        ,FieldName           VARCHAR(200)       NOT NULL
        ,Pattern             VARCHAR(1000)      NOT NULL
        ,MatchTimeoutMs      INT                NULL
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
        ,CONSTRAINT FK_QualityMatchesPatternEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_QualityMatchesPatternEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_QualityMatchesPatternEvaluationConfiguration_Id
    ON workflow.QualityMatchesPatternEvaluationConfiguration(Id);
GO

CREATE INDEX IX_QualityMatchesPatternEvaluationConfiguration_IsCurrent
    ON workflow.QualityMatchesPatternEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_QualityMatchesPatternEvaluationConfiguration_IsDeleted
    ON workflow.QualityMatchesPatternEvaluationConfiguration(IsDeleted);
GO

CREATE INDEX IX_QualityMatchesPatternEvaluationConfiguration_EvaluationRowId
    ON workflow.QualityMatchesPatternEvaluationConfiguration(EvaluationRowId);
GO

CREATE INDEX IX_QualityMatchesPatternEvaluationConfiguration_TenantId
    ON workflow.QualityMatchesPatternEvaluationConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The QualityMatchesPattern evaluation type: Rows whose field does not match the pattern break the check; a match that takes longer than MatchTimeoutMs, or the type''s own limit when it is null, is not judged.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'QualityMatchesPatternEvaluationConfiguration';
GO
