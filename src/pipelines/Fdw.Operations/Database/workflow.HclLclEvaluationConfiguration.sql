-- The HCL-LCL evaluation type (FDW-9501): one number a subject reports (MeasuredFact, a fact whose value kind is a number) against a high and a low control
-- limit. The limits are Stated (HighLimit and/or LowLimit) or Computed from the evaluation's own samples of the fact on the subject (ops.EvaluationSample): the
-- mean plus and minus SigmaMultiplier standard deviations of the newest SampleCount samples, judged once MinimumSamples are kept. LimitSource is a
-- ControlLimitSources option; which members each source states is checked by the evaluation type when an evaluation is saved, so no member has a default.
CREATE TABLE workflow.HclLclEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,MeasuredFact        VARCHAR(100)       NOT NULL
        ,LimitSource         VARCHAR(20)        NOT NULL
        ,HighLimit           FLOAT              NULL
        ,LowLimit            FLOAT              NULL
        ,SigmaMultiplier     FLOAT              NULL
        ,SampleCount         INT                NULL
        ,MinimumSamples      INT                NULL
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
        ,CONSTRAINT FK_HclLclEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_HclLclEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HclLclEvaluationConfiguration_Id
    ON workflow.HclLclEvaluationConfiguration(Id);
GO

CREATE INDEX IX_HclLclEvaluationConfiguration_IsCurrent
    ON workflow.HclLclEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_HclLclEvaluationConfiguration_IsDeleted
    ON workflow.HclLclEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HclLclEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.HclLclEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HclLclEvaluationConfiguration_TenantId
    ON workflow.HclLclEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HclLclEvaluationConfiguration_EvaluationRowId
    ON workflow.HclLclEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The HCL-LCL evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'HclLclEvaluationConfiguration';
GO
