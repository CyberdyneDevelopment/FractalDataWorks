-- A value a QualityInReferenceSet evaluation allows its field to hold (FDW-9497; a row of quality.QualityRuleReferenceValue in 1.8.0). An evaluation states at least
-- one; the type's factory refuses one that states none when it is built.
CREATE TABLE workflow.QualityInReferenceSetEvaluationValue
    (
         RowId                                         INT IDENTITY(1,1) NOT NULL
        ,Id                                            UNIQUEIDENTIFIER   NOT NULL
        ,QualityInReferenceSetEvaluationConfigurationRowId  INT                NOT NULL
        ,[Value]                                       VARCHAR(256)       NOT NULL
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
        ,CONSTRAINT FK_QualityInReferenceSetEvaluationValue_QualityInReferenceSetEvaluationConfiguration FOREIGN KEY (QualityInReferenceSetEvaluationConfigurationRowId) REFERENCES workflow.QualityInReferenceSetEvaluationConfiguration(RowId)
        ,CONSTRAINT PK_QualityInReferenceSetEvaluationValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_QualityInReferenceSetEvaluationValue_Id
    ON workflow.QualityInReferenceSetEvaluationValue(Id);
GO

CREATE INDEX IX_QualityInReferenceSetEvaluationValue_QualityInReferenceSetEvaluationConfigurationRowId
    ON workflow.QualityInReferenceSetEvaluationValue(QualityInReferenceSetEvaluationConfigurationRowId);
GO

CREATE INDEX IX_QualityInReferenceSetEvaluationValue_IsCurrent
    ON workflow.QualityInReferenceSetEvaluationValue(IsCurrent);
GO

CREATE INDEX IX_QualityInReferenceSetEvaluationValue_IsDeleted
    ON workflow.QualityInReferenceSetEvaluationValue(IsDeleted);
GO

CREATE UNIQUE INDEX UX_QualityInReferenceSetEvaluationValue_Configuration_Value_Current
    ON workflow.QualityInReferenceSetEvaluationValue(QualityInReferenceSetEvaluationConfigurationRowId, [Value])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_QualityInReferenceSetEvaluationValue_TenantId
    ON workflow.QualityInReferenceSetEvaluationValue(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A value a QualityInReferenceSet evaluation allows its field to hold.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'QualityInReferenceSetEvaluationValue';
GO
