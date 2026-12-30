-- The OrchestrationNode implementation: everything a OrchestrationNode carries. Reached only through its domain row --
-- OrchestrationNodeRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE pipe.OrchestrationNodeConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,OrchestrationNodeRowId  INT                NOT NULL
        ,NodeTypeId              INT                 NOT NULL
        ,ParentId                UNIQUEIDENTIFIER    NULL
        ,Ordinal                 INT                 NOT NULL
        ,IsEnabled               BIT                 NOT NULL
        ,StepFailurePolicy       VARCHAR(50)        NULL
        ,StageFailurePolicy      VARCHAR(50)        NULL
        ,MaxParallelPipelines    INT                 NULL
        ,RequireApprovalToRun    BIT                 NULL
        ,AllowResume             BIT                 NULL
        ,AllowCrossTenant        BIT                 NULL
        ,ResiliencyPolicyId      UNIQUEIDENTIFIER    NULL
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
        ,CONSTRAINT FK_OrchestrationNodeConfiguration_OrchestrationNode FOREIGN KEY (OrchestrationNodeRowId) REFERENCES pipe.OrchestrationNode(RowId)
        ,CONSTRAINT FK_OrchestrationNodeConfiguration_Parent FOREIGN KEY (ParentId) REFERENCES pipe.OrchestrationNode(Id)
        ,CONSTRAINT PK_OrchestrationNodeConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_OrchestrationNodeConfiguration_Id
    ON pipe.OrchestrationNodeConfiguration(Id);
GO

CREATE INDEX IX_OrchestrationNodeConfiguration_IsCurrent
    ON pipe.OrchestrationNodeConfiguration(IsCurrent);
GO

CREATE INDEX IX_OrchestrationNodeConfiguration_IsDeleted
    ON pipe.OrchestrationNodeConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_OrchestrationNodeConfiguration_OrchestrationNodeRowId_Current
    ON pipe.OrchestrationNodeConfiguration(OrchestrationNodeRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrchestrationNodeConfiguration_ParentId
    ON pipe.OrchestrationNodeConfiguration(ParentId);
GO

CREATE UNIQUE INDEX UX_OrchestrationNodeConfiguration_ParentId_Ordinal_Current
    ON pipe.OrchestrationNodeConfiguration(ParentId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_OrchestrationNodeConfiguration_NodeTypeId
    ON pipe.OrchestrationNodeConfiguration(NodeTypeId);
GO

CREATE INDEX IX_OrchestrationNodeConfiguration_TenantId
    ON pipe.OrchestrationNodeConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by OrchestrationNodeRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrchestrationNodeConfiguration_OrchestrationNodeRowId
    ON pipe.OrchestrationNodeConfiguration(OrchestrationNodeRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrchestrationNode configuration.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'OrchestrationNodeConfiguration';
GO
