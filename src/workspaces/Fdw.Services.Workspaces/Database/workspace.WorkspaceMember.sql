-- Why: Membership of a data project. An invitation that has not been accepted is not membership,
-- so State is separate from MemberRole.
CREATE TABLE workspace.WorkspaceMember
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)      NOT NULL
        -- Why a subject rather than a UserId: people share a project with a ROLE far more often
        -- than with a list of individuals — "the analysts get read", not eighteen separate grants.
        -- Expanding a role into N membership rows at grant time looks equivalent and is not: the
        -- rows are a snapshot, so someone joining Analysts afterwards silently does not get access,
        -- and nobody discovers it until they cannot open the project. Storing the role itself keeps
        -- membership correct as the role's own membership changes.
        ,SubjectType           VARCHAR(50)       NOT NULL
        ,SubjectId             UNIQUEIDENTIFIER   NOT NULL
        ,MemberRole            VARCHAR(50)       NOT NULL
        ,[State]               VARCHAR(50)       NOT NULL
        ,JoinedAt              DATETIMEOFFSET     NULL
        ,InvitedByUserId       UNIQUEIDENTIFIER   NULL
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
        ,CONSTRAINT PK_WorkspaceMember PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- Why a closed CHECK here but not on WorkspaceResource.ResourceType: a subject is a user or a role
-- and there is no third kind a future domain could contribute, whereas resource kinds grow with
-- every service domain that is referenced.
ALTER TABLE workspace.WorkspaceMember
    ADD CONSTRAINT CK_WorkspaceMember_SubjectType
    CHECK (SubjectType IN ('User', 'Role'));
GO

ALTER TABLE workspace.WorkspaceMember
    ADD CONSTRAINT CK_WorkspaceMember_MemberRole
    CHECK (MemberRole IN ('Owner', 'Steward', 'Contributor', 'Consumer', 'Observer'));
GO

ALTER TABLE workspace.WorkspaceMember
    ADD CONSTRAINT CK_WorkspaceMember_State
    CHECK ([State] IN ('Invited', 'Active', 'Suspended', 'Left'));
GO

CREATE INDEX IX_WorkspaceMember_Id
    ON workspace.WorkspaceMember(Id);
GO

CREATE INDEX IX_WorkspaceMember_IsCurrent
    ON workspace.WorkspaceMember(IsCurrent);
GO

CREATE INDEX IX_WorkspaceMember_IsDeleted
    ON workspace.WorkspaceMember(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceMember_Id_Current
    ON workspace.WorkspaceMember(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WorkspaceMember_WorkspaceId
    ON workspace.WorkspaceMember(WorkspaceConfigurationId);
GO

CREATE INDEX IX_WorkspaceMember_Subject
    ON workspace.WorkspaceMember(SubjectType, SubjectId);
GO

-- Why: a subject holds at most one role per workspace at a time. Scoped by SubjectType so a user
-- and a role that happen to share an id are not treated as the same member.
CREATE UNIQUE INDEX UX_WorkspaceMember_Workspace_Subject_Current
    ON workspace.WorkspaceMember(WorkspaceConfigurationId, SubjectType, SubjectId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-4239: the column holds the Id of the workspace (the Id of its row in workspace.DataWorkspaceConfiguration or workspace.DataDevelopmentWorkspaceConfiguration), not a RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.DataWorkspaceConfiguration,workspace.DataDevelopmentWorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceMember',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
