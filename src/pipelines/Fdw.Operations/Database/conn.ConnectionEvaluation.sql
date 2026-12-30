-- A connection carries an evaluation (FDW-3936): one row per subject and evaluation, holding its own Id (app-minted, as on every platform table) and the two Ids,
-- and nothing else. Attaching inserts a row; detaching retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed. SubjectId cites the Connection domain row's Id with no foreign key (FDW-8397: the row is versioned on write); every evaluation link table names it SubjectId, so one reader serves them all.
CREATE TABLE conn.ConnectionEvaluation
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
        ,CONSTRAINT PK_ConnectionEvaluation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_ConnectionEvaluation_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
        -- SubjectId cites the Connection domain row's Id with no foreign key (FDW-8397): the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current). The evaluation link asks the citation check (ConnectionEvaluationSubjectKind).
    );
GO

CREATE UNIQUE INDEX UX_ConnectionEvaluation_Id_Current
    ON conn.ConnectionEvaluation(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ConnectionEvaluation_IsCurrent
    ON conn.ConnectionEvaluation(IsCurrent);
GO

CREATE INDEX IX_ConnectionEvaluation_IsDeleted
    ON conn.ConnectionEvaluation(IsDeleted);
GO

CREATE INDEX IX_ConnectionEvaluation_SubjectId
    ON conn.ConnectionEvaluation(SubjectId);
GO

CREATE INDEX IX_ConnectionEvaluation_EvaluationId
    ON conn.ConnectionEvaluation(EvaluationId);
GO

CREATE INDEX IX_ConnectionEvaluation_TenantId
    ON conn.ConnectionEvaluation(TenantId);
GO

-- Why: a connection carries an evaluation at most once.
CREATE UNIQUE INDEX UX_ConnectionEvaluation_SubjectId_EvaluationId_Current
    ON conn.ConnectionEvaluation(SubjectId, EvaluationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConnectionEvaluation_Id
    ON conn.ConnectionEvaluation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The evaluations a connection carries: one row per subject and evaluation, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionEvaluation';
GO
