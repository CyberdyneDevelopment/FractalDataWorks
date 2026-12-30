-- A data set carries an evaluation (FDW-3936): one row per subject and evaluation, holding its own Id (app-minted, as on every platform table) and the two Ids,
-- and nothing else. Attaching inserts a row; detaching retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed. SubjectId cites the DataSet domain row's Id with no foreign key (the row is versioned on write, so its Id repeats across versions); the API checks the data set exists before an evaluation is attached. Every evaluation link table names it SubjectId, so one reader serves them all.
CREATE TABLE data.DataSetEvaluation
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
        ,CONSTRAINT PK_DataSetEvaluation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_DataSetEvaluation_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
    );
GO

CREATE UNIQUE INDEX UX_DataSetEvaluation_Id_Current
    ON data.DataSetEvaluation(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetEvaluation_IsCurrent
    ON data.DataSetEvaluation(IsCurrent);
GO

CREATE INDEX IX_DataSetEvaluation_IsDeleted
    ON data.DataSetEvaluation(IsDeleted);
GO

CREATE INDEX IX_DataSetEvaluation_SubjectId
    ON data.DataSetEvaluation(SubjectId);
GO

CREATE INDEX IX_DataSetEvaluation_EvaluationId
    ON data.DataSetEvaluation(EvaluationId);
GO

CREATE INDEX IX_DataSetEvaluation_TenantId
    ON data.DataSetEvaluation(TenantId);
GO

-- Why: a data set carries an evaluation at most once.
CREATE UNIQUE INDEX UX_DataSetEvaluation_SubjectId_EvaluationId_Current
    ON data.DataSetEvaluation(SubjectId, EvaluationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetEvaluation_Id
    ON data.DataSetEvaluation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The evaluations a data set carries: one row per subject and evaluation, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataSetEvaluation';
GO
