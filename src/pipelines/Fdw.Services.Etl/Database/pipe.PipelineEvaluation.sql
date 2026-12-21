-- A pipeline carries an evaluation (FDW-3936): one row per subject and evaluation, holding its own Id (app-minted, as on every platform table) and the two Ids,
-- and nothing else. Attaching inserts a row; detaching retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed. SubjectId holds a foreign key to the Pipeline domain row's Id; every evaluation link table names it SubjectId, so one reader serves them all.
CREATE TABLE pipe.PipelineEvaluation
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,SubjectId           UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationId         UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_PipelineEvaluation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_PipelineEvaluation_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
        ,CONSTRAINT FK_PipelineEvaluation_Pipeline FOREIGN KEY (SubjectId) REFERENCES pipe.Pipeline(Id)
    );
GO

CREATE UNIQUE INDEX UX_PipelineEvaluation_Id_Current
    ON pipe.PipelineEvaluation(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineEvaluation_IsCurrent
    ON pipe.PipelineEvaluation(IsCurrent);
GO

CREATE INDEX IX_PipelineEvaluation_IsDeleted
    ON pipe.PipelineEvaluation(IsDeleted);
GO

CREATE INDEX IX_PipelineEvaluation_SubjectId
    ON pipe.PipelineEvaluation(SubjectId);
GO

CREATE INDEX IX_PipelineEvaluation_EvaluationId
    ON pipe.PipelineEvaluation(EvaluationId);
GO

CREATE INDEX IX_PipelineEvaluation_TenantId
    ON pipe.PipelineEvaluation(TenantId);
GO

-- Why: a pipeline carries an evaluation at most once.
CREATE UNIQUE INDEX UX_PipelineEvaluation_SubjectId_EvaluationId_Current
    ON pipe.PipelineEvaluation(SubjectId, EvaluationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineEvaluation_Id
    ON pipe.PipelineEvaluation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The evaluations a pipeline carries: one row per subject and evaluation, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineEvaluation';
GO
