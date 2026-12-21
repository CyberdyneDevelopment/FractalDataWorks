-- The server carries an evaluation (FDW-3936): one row per subject and evaluation, holding its own Id (app-minted, as on every platform table) and the two Ids,
-- and nothing else. Attaching inserts a row; detaching retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed. SubjectId holds the Id of the tenant the evaluation belongs to: the server has no domain row, so there is no foreign key on it.
CREATE TABLE workflow.ServerEvaluation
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
        ,CONSTRAINT PK_ServerEvaluation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_ServerEvaluation_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
    );
GO

CREATE UNIQUE INDEX UX_ServerEvaluation_Id_Current
    ON workflow.ServerEvaluation(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ServerEvaluation_IsCurrent
    ON workflow.ServerEvaluation(IsCurrent);
GO

CREATE INDEX IX_ServerEvaluation_IsDeleted
    ON workflow.ServerEvaluation(IsDeleted);
GO

CREATE INDEX IX_ServerEvaluation_SubjectId
    ON workflow.ServerEvaluation(SubjectId);
GO

CREATE INDEX IX_ServerEvaluation_EvaluationId
    ON workflow.ServerEvaluation(EvaluationId);
GO

CREATE INDEX IX_ServerEvaluation_TenantId
    ON workflow.ServerEvaluation(TenantId);
GO

-- Why: the server carries an evaluation at most once.
CREATE UNIQUE INDEX UX_ServerEvaluation_SubjectId_EvaluationId_Current
    ON workflow.ServerEvaluation(SubjectId, EvaluationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ServerEvaluation_Id
    ON workflow.ServerEvaluation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The evaluations the server carries: one row per subject and evaluation, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'ServerEvaluation';
GO
