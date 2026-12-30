-- The Evaluation domain (FDW-3936): Id, Name, Domain and Implementation. The Implementation is the name of the evaluation type (an option of EvaluationTypes) and says what subject the
-- evaluation judges and which values its rules may name. Everything else an evaluation is lives on the table of its type (workflow.<Type>EvaluationConfiguration, FDW-9499), reached through this row.
CREATE TABLE workflow.Evaluation
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_Evaluation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- Why unique across every row: the link tables of every subject kind hold a foreign key to the evaluation's Id, as the tag links hold one to the tag's.
CREATE UNIQUE INDEX UX_Evaluation_Id
    ON workflow.Evaluation(Id);
GO

CREATE INDEX IX_Evaluation_IsCurrent
    ON workflow.Evaluation(IsCurrent);
GO

CREATE INDEX IX_Evaluation_IsDeleted
    ON workflow.Evaluation(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Evaluation_Name_Tenant_Current
    ON workflow.Evaluation([Name], TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
