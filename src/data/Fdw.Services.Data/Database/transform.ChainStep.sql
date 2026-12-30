CREATE TABLE transform.ChainStep
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ChainDefinitionId        UNIQUEIDENTIFIER   NOT NULL
        ,ChainDefinitionRowId     INT   NOT NULL
        ,StepId                   VARCHAR(256)      NOT NULL
        ,[Name]                   VARCHAR(256)      NOT NULL
        ,OperationType            VARCHAR(100)      NOT NULL
        ,TargetField              VARCHAR(256)      NOT NULL
        ,IsAggregation            BIT                NOT NULL DEFAULT 0
        ,IsConditional            BIT                NOT NULL DEFAULT 0
        ,Condition                VARCHAR(2000)     NULL
        ,Ordinal                  INT                NOT NULL DEFAULT 0
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ChainStep_ChainDefinition FOREIGN KEY (ChainDefinitionRowId) REFERENCES transform.ChainDefinition(RowId)
        ,CONSTRAINT PK_ChainStep PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by ChainDefinitionRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ChainStep_ChainDefinitionRowId
    ON transform.ChainStep(ChainDefinitionRowId);
GO

CREATE INDEX IX_ChainStep_Id
    ON transform.ChainStep(Id);
GO

CREATE INDEX IX_ChainStep_IsCurrent
    ON transform.ChainStep(IsCurrent);
GO

CREATE INDEX IX_ChainStep_IsDeleted
    ON transform.ChainStep(IsDeleted);
GO

CREATE INDEX IX_ChainStep_ChainDefinitionId
    ON transform.ChainStep(ChainDefinitionId);
GO

CREATE UNIQUE INDEX UX_ChainStep_Id_Current
    ON transform.ChainStep(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ChainStep_ChainDefinitionId_Ordinal_Current
    ON transform.ChainStep(ChainDefinitionId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ChainStep_TenantId
    ON transform.ChainStep(TenantId);
GO
