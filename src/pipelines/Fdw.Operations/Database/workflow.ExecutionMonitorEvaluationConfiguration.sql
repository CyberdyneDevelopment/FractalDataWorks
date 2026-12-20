-- The ExecutionMonitor evaluation type (FDW-9502): whether a pipeline's runs or a schedule's fires happen in time. StartWithinSeconds is how long a run or fire may
-- wait to start; the expected run time is Stated (RunWithinSeconds) or computed from History: the mean plus SigmaMultiplier standard deviations of the run times of
-- the newest HistoryRunCount ended runs, judged once MinimumRuns have ended. WindowEvaluationId is a DateWindow evaluation (workflow.Evaluation.Id) whose window must
-- hold a run. ExpectationSource is an ExpectationSources option; which members each source states is checked by the evaluation type when an evaluation is saved, so no
-- member has a default.
CREATE TABLE workflow.ExecutionMonitorEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,ExpectationSource   VARCHAR(20)        NOT NULL
        ,StartWithinSeconds  INT                NULL
        ,RunWithinSeconds    INT                NULL
        ,HistoryRunCount     INT                NULL
        ,SigmaMultiplier     FLOAT              NULL
        ,MinimumRuns         INT                NULL
        ,WindowEvaluationId  UNIQUEIDENTIFIER   NULL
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
        ,CONSTRAINT FK_ExecutionMonitorEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_ExecutionMonitorEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ExecutionMonitorEvaluationConfiguration_Id
    ON workflow.ExecutionMonitorEvaluationConfiguration(Id);
GO

CREATE INDEX IX_ExecutionMonitorEvaluationConfiguration_IsCurrent
    ON workflow.ExecutionMonitorEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_ExecutionMonitorEvaluationConfiguration_IsDeleted
    ON workflow.ExecutionMonitorEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ExecutionMonitorEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.ExecutionMonitorEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ExecutionMonitorEvaluationConfiguration_TenantId
    ON workflow.ExecutionMonitorEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ExecutionMonitorEvaluationConfiguration_EvaluationRowId
    ON workflow.ExecutionMonitorEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ExecutionMonitor evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'ExecutionMonitorEvaluationConfiguration';
GO
