-- A template a workspace is made from: the two settings, and in the tables it owns the item types, roles and rights a workspace starts with. A workspace gets a copy, so a
-- later change of the template changes no workspace. A template in the global tenant is offered to every tenant; a tenant may have its own beside them.
CREATE TABLE workspace.WorkspaceTemplateConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,WorkspaceTemplateRowId INT               NOT NULL
        ,SingularName          VARCHAR(100)       NOT NULL
        ,PluralName            VARCHAR(100)       NOT NULL
        -- Offered to a person who makes a workspace. A template that is not offered may still be the one a new organization's workspace is made from.
        ,IsOffered             BIT                NOT NULL
        -- The template a request that names none gets. One in each tenant at most; a tenant's own goes before the global tenant's.
        ,IsDefault             BIT                NOT NULL
        ,HoldsDevelopmentWork  BIT                NOT NULL
        ,AcceptsPromotions     BIT                NOT NULL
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
        ,CONSTRAINT FK_WorkspaceTemplateConfiguration_WorkspaceTemplate FOREIGN KEY (WorkspaceTemplateRowId) REFERENCES workspace.WorkspaceTemplate(RowId)
        ,CONSTRAINT PK_WorkspaceTemplateConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WorkspaceTemplateConfiguration_IsCurrent
    ON workspace.WorkspaceTemplateConfiguration(IsCurrent);
GO

CREATE INDEX IX_WorkspaceTemplateConfiguration_IsDeleted
    ON workspace.WorkspaceTemplateConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplateConfiguration_WorkspaceTemplateRowId_Current
    ON workspace.WorkspaceTemplateConfiguration(WorkspaceTemplateRowId)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplateConfiguration_Id_Current
    ON workspace.WorkspaceTemplateConfiguration(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplateConfiguration_Default_Current
    ON workspace.WorkspaceTemplateConfiguration(TenantId)
    WHERE IsDefault = 1 AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WorkspaceTemplateConfiguration_Id
    ON workspace.WorkspaceTemplateConfiguration(Id);
GO

CREATE INDEX IX_WorkspaceTemplateConfiguration_WorkspaceTemplateRowId
    ON workspace.WorkspaceTemplateConfiguration(WorkspaceTemplateRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A template a workspace is made from: what it may hold, its roles and what each may do.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceTemplateConfiguration';
GO
