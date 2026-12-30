-- An outcome a PipelineRun evaluation counts as a failure (FDW-9496; the CountedOutcomes parameter rows of workflow.EvaluationParameter in 1.8.0): the name of an option of
-- PipelineRunOutcomes that a run is counted by, Failed or TimedOut. An evaluation states at least one; the evaluation type refuses one that states none, or states another
-- outcome, when it is built, so the names are not repeated here.
CREATE TABLE workflow.PipelineRunEvaluationOutcome
    (
         RowId                                    INT IDENTITY(1,1) NOT NULL
        ,Id                                       UNIQUEIDENTIFIER   NOT NULL
        ,PipelineRunEvaluationConfigurationRowId  INT                NOT NULL
        ,Outcome                                  VARCHAR(20)        NOT NULL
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
        ,CONSTRAINT FK_PipelineRunEvaluationOutcome_PipelineRunEvaluationConfiguration FOREIGN KEY (PipelineRunEvaluationConfigurationRowId) REFERENCES workflow.PipelineRunEvaluationConfiguration(RowId)
        ,CONSTRAINT PK_PipelineRunEvaluationOutcome PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineRunEvaluationOutcome_Id
    ON workflow.PipelineRunEvaluationOutcome(Id);
GO

CREATE INDEX IX_PipelineRunEvaluationOutcome_PipelineRunEvaluationConfigurationRowId
    ON workflow.PipelineRunEvaluationOutcome(PipelineRunEvaluationConfigurationRowId);
GO

CREATE INDEX IX_PipelineRunEvaluationOutcome_IsCurrent
    ON workflow.PipelineRunEvaluationOutcome(IsCurrent);
GO

CREATE INDEX IX_PipelineRunEvaluationOutcome_IsDeleted
    ON workflow.PipelineRunEvaluationOutcome(IsDeleted);
GO

CREATE UNIQUE INDEX UX_PipelineRunEvaluationOutcome_Configuration_Outcome_Current
    ON workflow.PipelineRunEvaluationOutcome(PipelineRunEvaluationConfigurationRowId, Outcome)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineRunEvaluationOutcome_TenantId
    ON workflow.PipelineRunEvaluationOutcome(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'An outcome a PipelineRun evaluation counts as a failure.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'PipelineRunEvaluationOutcome';
GO
