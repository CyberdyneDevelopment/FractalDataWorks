-- The WorkspaceTemplate domain: Id, Name, Domain and Implementation. What a template is lives on workspace.WorkspaceTemplateConfiguration, reached through this row.
CREATE TABLE workspace.WorkspaceTemplate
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
        ,CONSTRAINT PK_WorkspaceTemplate PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WorkspaceTemplate_Id
    ON workspace.WorkspaceTemplate(Id);
GO

CREATE INDEX IX_WorkspaceTemplate_IsCurrent
    ON workspace.WorkspaceTemplate(IsCurrent);
GO

CREATE INDEX IX_WorkspaceTemplate_IsDeleted
    ON workspace.WorkspaceTemplate(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplate_Name_Tenant_Current
    ON workspace.WorkspaceTemplate([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplate_Name_Global_Current
    ON workspace.WorkspaceTemplate([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- One shared row of a name (FDW-10935): a tenant without its own row reads the shared one, and nothing orders two. The global and default tenant.
CREATE UNIQUE INDEX UX_WorkspaceTemplate_Name_Shared_Current
    ON workspace.WorkspaceTemplate([Name])
    WHERE TenantId IN ('FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE') AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every
-- row, and citations (a {X}Id column on another table) hold a Foreign key to it.
CREATE UNIQUE INDEX UX_WorkspaceTemplate_Id
    ON workspace.WorkspaceTemplate(Id);
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The WorkspaceTemplate domain -- names the implementation that holds each template.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceTemplate';
GO
