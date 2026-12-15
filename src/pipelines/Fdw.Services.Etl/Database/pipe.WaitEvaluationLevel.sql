-- FDW-3161. The level of evaluations on waiting pipeline runs that the server, a pipeline or a schedule states: its mode (Inherit, Own or None, a name of the type
-- collection WaitEvaluationModes). The evaluations of an Own level are the Waits evaluations attached to the same owner (FDW-9495). An owner with no row here states
-- nothing and inherits. The server must have a row, with mode Own or None.
CREATE TABLE pipe.WaitEvaluationLevel
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        -- Server, Pipeline or Schedule. The owner of the server's level has no name.
        ,OwnerKind               VARCHAR(20)       NOT NULL
        ,OwnerName               VARCHAR(200)      NULL
        ,Mode                    VARCHAR(100)      NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT CK_WaitEvaluationLevel_Owner CHECK ((OwnerKind = 'Server' AND OwnerName IS NULL) OR (OwnerKind <> 'Server' AND OwnerName IS NOT NULL))
        ,CONSTRAINT PK_WaitEvaluationLevel PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_WaitEvaluationLevel_Owner
    ON pipe.WaitEvaluationLevel(OwnerKind, OwnerName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WaitEvaluationLevel_Id
    ON pipe.WaitEvaluationLevel(Id);
GO

CREATE INDEX IX_WaitEvaluationLevel_IsCurrent
    ON pipe.WaitEvaluationLevel(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WaitEvaluationLevel_TenantId
    ON pipe.WaitEvaluationLevel(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The level of evaluations on waiting pipeline runs the server, a pipeline or a schedule states: its mode. An owner with no row states nothing and inherits.', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'WaitEvaluationLevel';
GO
