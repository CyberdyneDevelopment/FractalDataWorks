-- Why: Signing up for a project. Deliberately mirrors msg.AccessRequest column-for-column so the
-- review path is a shape reviewers already know. It lives in ConfigurationDb rather than OpsDb
-- because the result of approving it is configuration.
CREATE TABLE workspace.WorkspaceMembershipRequest
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)      NOT NULL
        -- A request is always raised BY a person, even when it asks for a role to be added.
        ,RequestedByUserId     UNIQUEIDENTIFIER   NOT NULL
        ,SubjectType           VARCHAR(50)       NOT NULL
        ,SubjectId             UNIQUEIDENTIFIER   NOT NULL
        ,RequestedRole         VARCHAR(50)       NOT NULL
        ,Justification         VARCHAR(MAX)      NULL
        ,[Status]              VARCHAR(50)       NOT NULL
        ,ReviewedByUserId      UNIQUEIDENTIFIER   NULL
        ,ReviewedAt            DATETIMEOFFSET     NULL
        ,ReviewNotes           VARCHAR(MAX)      NULL
        ,ExpiresAt             DATETIMEOFFSET     NULL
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
        ,CONSTRAINT PK_WorkspaceMembershipRequest PRIMARY KEY CLUSTERED (RowId)
    );
GO

ALTER TABLE workspace.WorkspaceMembershipRequest
    ADD CONSTRAINT CK_WorkspaceMembershipRequest_SubjectType
    CHECK (SubjectType IN ('User', 'Role'));
GO

ALTER TABLE workspace.WorkspaceMembershipRequest
    ADD CONSTRAINT CK_WorkspaceMembershipRequest_RequestedRole
    CHECK (RequestedRole IN ('Owner', 'Steward', 'Contributor', 'Consumer', 'Observer'));
GO

ALTER TABLE workspace.WorkspaceMembershipRequest
    ADD CONSTRAINT CK_WorkspaceMembershipRequest_Status
    CHECK ([Status] IN ('Pending', 'Approved', 'Declined', 'Withdrawn', 'Expired'));
GO

CREATE INDEX IX_WorkspaceMembershipRequest_Id
    ON workspace.WorkspaceMembershipRequest(Id);
GO

CREATE INDEX IX_WorkspaceMembershipRequest_IsCurrent
    ON workspace.WorkspaceMembershipRequest(IsCurrent);
GO

CREATE INDEX IX_WorkspaceMembershipRequest_IsDeleted
    ON workspace.WorkspaceMembershipRequest(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceMembershipRequest_Id_Current
    ON workspace.WorkspaceMembershipRequest(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WorkspaceMembershipRequest_WorkspaceId
    ON workspace.WorkspaceMembershipRequest(WorkspaceConfigurationId);
GO

CREATE INDEX IX_WorkspaceMembershipRequest_RequestedByUserId
    ON workspace.WorkspaceMembershipRequest(RequestedByUserId);
GO

-- Why: the review queue reads pending rows only; a filtered index keeps it off the full scan.
CREATE INDEX IX_WorkspaceMembershipRequest_Pending
    ON workspace.WorkspaceMembershipRequest(WorkspaceConfigurationId)
    WHERE [Status] = 'Pending' AND IsCurrent = 1;
GO

-- FDW-4239: the column holds the Id of the workspace (the Id of its row in workspace.DataWorkspaceConfiguration or workspace.DataDevelopmentWorkspaceConfiguration), not a RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.DataWorkspaceConfiguration,workspace.DataDevelopmentWorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceMembershipRequest',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
