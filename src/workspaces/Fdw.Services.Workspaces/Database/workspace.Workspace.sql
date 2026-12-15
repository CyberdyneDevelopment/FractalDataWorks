-- The Workspace domain: Id, Name, Domain and Implementation. Everything a Workspace is lives on
-- the workspace implementation tables (workspace.DataWorkspaceConfiguration and workspace.DataDevelopmentWorkspaceConfiguration), reached through this row.
CREATE TABLE workspace.Workspace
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
        ,CONSTRAINT PK_Workspace PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Workspace_Id
    ON workspace.Workspace(Id);
GO

CREATE INDEX IX_Workspace_IsCurrent
    ON workspace.Workspace(IsCurrent);
GO

CREATE INDEX IX_Workspace_IsDeleted
    ON workspace.Workspace(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Workspace_Name_Tenant_Current
    ON workspace.Workspace([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Workspace_Name_Global_Current
    ON workspace.Workspace([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every
-- row, and citations (a {X}Id column on another table) hold a Foreign key to it.
CREATE UNIQUE INDEX UX_Workspace_Id
    ON workspace.Workspace(Id);
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Workspace domain -- names the implementation that holds each Workspace.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'Workspace';
GO
