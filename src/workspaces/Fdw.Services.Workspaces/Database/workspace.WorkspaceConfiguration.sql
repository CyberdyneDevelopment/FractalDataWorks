-- The Workspace implementation: everything a Workspace carries. Reached only through its domain row --
-- WorkspaceRowId is the foreign key to the domain row; Id is the domain row's Id (FDW-4239), which every version keeps.
-- A workspace's description is a row of catalog.Description under the description type Workspace (FDW-6208), not a column here.
CREATE TABLE workspace.WorkspaceConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,WorkspaceRowId  INT                NOT NULL
        ,DisplayName     VARCHAR(200)      NULL
        ,Purpose         VARCHAR(MAX)      NULL
        ,Status          VARCHAR(50)       NOT NULL
        ,Visibility      VARCHAR(50)       NOT NULL
        ,JoinPolicy      VARCHAR(50)       NOT NULL
        -- The member role an AutoApprove workspace grants to whoever asks (FDW-1070). Required for
        -- AutoApprove and NULL for every other policy, so the value always means what the policy does
        -- with it. Never Owner or Steward: a role that manages members is never handed to whoever asks.
        ,AutoApproveRole VARCHAR(50)       NULL
        ,OwnerUserId     UNIQUEIDENTIFIER   NOT NULL
        ,StandInSeed     VARCHAR(100)      NULL
        -- The organization of the workspace's tenant this workspace belongs to (FDW-2338). Always stated (FDW-3668): a workspace
        -- made without one is placed in its tenant's default organization (tenant.Organization.IsDefault) by the code that
        -- creates it, which fails when the tenant has none. The column holds a real organization, never a stand-in.
        ,OrganizationId  UNIQUEIDENTIFIER   NOT NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId    INT                NOT NULL DEFAULT (470168002)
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
        ,CONSTRAINT FK_WorkspaceConfiguration_Workspace FOREIGN KEY (WorkspaceRowId) REFERENCES workspace.Workspace(RowId)
        ,CONSTRAINT PK_WorkspaceConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_WorkspaceConfiguration_AutoApproveRole CHECK (
            (JoinPolicy = 'AutoApprove' AND AutoApproveRole IN ('Contributor', 'Consumer', 'Observer'))
            OR (JoinPolicy <> 'AutoApprove' AND AutoApproveRole IS NULL))
    );
GO

CREATE INDEX IX_WorkspaceConfiguration_IsCurrent
    ON workspace.WorkspaceConfiguration(IsCurrent);
GO

CREATE INDEX IX_WorkspaceConfiguration_IsDeleted
    ON workspace.WorkspaceConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceConfiguration_WorkspaceRowId_Current
    ON workspace.WorkspaceConfiguration(WorkspaceRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-4239: one current version of a workspace per Id, which is what the rows that hold the workspace's Id join to.
CREATE UNIQUE INDEX UX_WorkspaceConfiguration_Id_Current
    ON workspace.WorkspaceConfiguration(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WorkspaceConfiguration_OwnerUserId
    ON workspace.WorkspaceConfiguration(OwnerUserId);
GO

CREATE INDEX IX_WorkspaceConfiguration_OrganizationId
    ON workspace.WorkspaceConfiguration(OrganizationId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Workspace configuration.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceConfiguration';
GO
