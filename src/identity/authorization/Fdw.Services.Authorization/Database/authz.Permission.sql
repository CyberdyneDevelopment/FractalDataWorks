-- The Permission domain: Id, Name, Domain and Implementation, plus everything a list of permissions
-- shows (its own domain, resource, action, scope, category, display name and description), so a list
-- reads this table alone. They live here and only here: reading a permission stamps them onto its
-- implementation, and saving one whose values differ writes a new version of this row from them
-- (FDW-978, FDW-1002). PermissionDomain is the permission's own domain (for example "users"); Domain
-- above is the domain this row belongs to, which is always "Permission".
CREATE TABLE authz.Permission
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,PermissionDomain    VARCHAR(100)      NOT NULL
        ,Resource            VARCHAR(100)      NOT NULL
        ,Action              VARCHAR(50)       NOT NULL
        ,Scope               VARCHAR(20)       NOT NULL
        ,DisplayName         VARCHAR(300)      NULL
        ,Category            VARCHAR(100)      NULL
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
        ,CONSTRAINT PK_Permission PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Permission_Id
    ON authz.Permission(Id);
GO

CREATE INDEX IX_Permission_IsCurrent
    ON authz.Permission(IsCurrent);
GO

CREATE INDEX IX_Permission_IsDeleted
    ON authz.Permission(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Permission_Name_Current
    ON authz.Permission([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Permission_Id_Current
    ON authz.Permission(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Permission_PermissionDomain
    ON authz.Permission(PermissionDomain);
GO

CREATE INDEX IX_Permission_Resource
    ON authz.Permission(Resource);
GO

CREATE UNIQUE INDEX UX_Permission_PermissionDomain_Resource_Action_Current
    ON authz.Permission(PermissionDomain, Resource, [Action])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Permission_TenantId
    ON authz.Permission(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Permission domain -- names the implementation that holds each Permission.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'Permission';
GO
