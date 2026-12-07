-- Why: What belongs to a project. Relationship separates what a workspace OWNS (the sets it
-- sketched — archiving cascades) from what it merely USES (a shared connection — it does not).
-- Without that distinction "what does archiving do" has no well-defined answer.
CREATE TABLE workspace.WorkspaceResource
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)      NOT NULL
        -- Why: deliberately NO CHECK constraint. The resource-kind set grows with every service
        -- domain (DataSet, DataStore, Connection, OrchestrationNode, Pipeline, Schedule,
        -- Calculation, Transform, Expectation, EscalationPolicy, GlossaryTerm, Snapshot,
        -- DataView...). A CHECK makes each new domain a schema change; the provider validates
        -- against the WorkspaceResourceKinds TypeCollection and fails loud on an unknown kind.
        ,ResourceType          VARCHAR(50)       NOT NULL
        ,ResourceId            UNIQUEIDENTIFIER   NOT NULL
        ,Relationship          VARCHAR(50)       NOT NULL
        ,AddedByUserId         UNIQUEIDENTIFIER   NOT NULL
        -- Why nullable: a node that has never been placed must come back with NO position so the
        -- client can auto-layout it. Defaulting to 0,0 would stack every new node in the corner and
        -- make "unplaced" indistinguishable from "placed at the origin".
        ,X                     DECIMAL(18,4)     NULL
        ,Y                     DECIMAL(18,4)     NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the workspace, which a save of the workspace keeps. Last in the table, where the in-place migration puts it.
        ,WorkspaceConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WorkspaceResource PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- Why: Relationship IS a closed set — unlike ResourceType it does not grow with new domains.
ALTER TABLE workspace.WorkspaceResource
    ADD CONSTRAINT CK_WorkspaceResource_Relationship
    CHECK (Relationship IN ('Owns', 'Uses', 'Produces'));
GO

CREATE INDEX IX_WorkspaceResource_Id
    ON workspace.WorkspaceResource(Id);
GO

CREATE INDEX IX_WorkspaceResource_IsCurrent
    ON workspace.WorkspaceResource(IsCurrent);
GO

CREATE INDEX IX_WorkspaceResource_IsDeleted
    ON workspace.WorkspaceResource(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceResource_Id_Current
    ON workspace.WorkspaceResource(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WorkspaceResource_WorkspaceId
    ON workspace.WorkspaceResource(WorkspaceConfigurationId);
GO

CREATE INDEX IX_WorkspaceResource_Resource
    ON workspace.WorkspaceResource(ResourceType, ResourceId);
GO

-- Why: a resource appears at most once per workspace per kind. It may belong to several workspaces.
CREATE UNIQUE INDEX UX_WorkspaceResource_Workspace_Type_Resource_Current
    ON workspace.WorkspaceResource(WorkspaceConfigurationId, ResourceType, ResourceId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-4239: the column holds the Id of the workspace (the Id of its row in workspace.DataWorkspaceConfiguration or workspace.DataDevelopmentWorkspaceConfiguration), not a RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.DataWorkspaceConfiguration,workspace.DataDevelopmentWorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceResource',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
