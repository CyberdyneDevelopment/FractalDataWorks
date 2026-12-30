-- The OrchestrationNode domain: Id, Name, Domain and Implementation. Everything a OrchestrationNode is lives on
-- pipe.OrchestrationNodeConfiguration, reached through this row.
CREATE TABLE pipe.OrchestrationNode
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
        ,CONSTRAINT PK_OrchestrationNode PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrchestrationNode_Id
    ON pipe.OrchestrationNode(Id);
GO

CREATE INDEX IX_OrchestrationNode_IsCurrent
    ON pipe.OrchestrationNode(IsCurrent);
GO

CREATE INDEX IX_OrchestrationNode_IsDeleted
    ON pipe.OrchestrationNode(IsDeleted);
GO

CREATE INDEX IX_OrchestrationNode_Name
    ON pipe.OrchestrationNode([Name]);
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every
-- row, and citations (a {X}Id column on another table) hold a Foreign key to it.
CREATE UNIQUE INDEX UX_OrchestrationNode_Id
    ON pipe.OrchestrationNode(Id);
GO

CREATE INDEX IX_OrchestrationNode_TenantId
    ON pipe.OrchestrationNode(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrchestrationNode domain -- names the implementation that holds each OrchestrationNode.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'OrchestrationNode';
GO
