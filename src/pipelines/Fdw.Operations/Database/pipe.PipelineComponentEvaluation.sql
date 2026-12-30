-- A component of a pipeline graph carries an evaluation (FDW-3936): one row per subject and evaluation, holding its own Id (app-minted, as on every platform table) and the two Ids,
-- and nothing else. Attaching inserts a row; detaching retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed. SubjectId holds the logical Id of the PipelineComponent and has no foreign key: a component is a versioned row that is re-versioned with its graph, so its Id repeats across versions and is unique only among current rows (UX_PipelineComponent_Id_Current is filtered, and a foreign key cannot use a filtered index); it is cited as catalog.Category.ParentCategoryId is. Every evaluation link table names it SubjectId, so one reader serves them all.
CREATE TABLE pipe.PipelineComponentEvaluation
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
        ,CONSTRAINT PK_PipelineComponentEvaluation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_PipelineComponentEvaluation_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
    );
GO

CREATE UNIQUE INDEX UX_PipelineComponentEvaluation_Id_Current
    ON pipe.PipelineComponentEvaluation(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentEvaluation_IsCurrent
    ON pipe.PipelineComponentEvaluation(IsCurrent);
GO

CREATE INDEX IX_PipelineComponentEvaluation_IsDeleted
    ON pipe.PipelineComponentEvaluation(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentEvaluation_SubjectId
    ON pipe.PipelineComponentEvaluation(SubjectId);
GO

CREATE INDEX IX_PipelineComponentEvaluation_EvaluationId
    ON pipe.PipelineComponentEvaluation(EvaluationId);
GO

CREATE INDEX IX_PipelineComponentEvaluation_TenantId
    ON pipe.PipelineComponentEvaluation(TenantId);
GO

-- Why: a component of a pipeline graph carries an evaluation at most once.
CREATE UNIQUE INDEX UX_PipelineComponentEvaluation_SubjectId_EvaluationId_Current
    ON pipe.PipelineComponentEvaluation(SubjectId, EvaluationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineComponentEvaluation_Id
    ON pipe.PipelineComponentEvaluation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The evaluations a component of a pipeline graph carries: one row per subject and evaluation, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineComponentEvaluation';
GO
