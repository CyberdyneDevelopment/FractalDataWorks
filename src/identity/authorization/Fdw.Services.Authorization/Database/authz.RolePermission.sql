-- The RolePermission domain: Id, Name, Domain and Implementation. Everything a RolePermission is lives on
-- authz.RolePermissionConfiguration, reached through this row.
CREATE TABLE authz.RolePermission
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(320)      NOT NULL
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
        ,CONSTRAINT PK_RolePermission PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_RolePermission_Id
    ON authz.RolePermission(Id);
GO

CREATE INDEX IX_RolePermission_IsCurrent
    ON authz.RolePermission(IsCurrent);
GO

CREATE INDEX IX_RolePermission_IsDeleted
    ON authz.RolePermission(IsDeleted);
GO

CREATE INDEX IX_RolePermission_Name
    ON authz.RolePermission([Name]);
GO

CREATE UNIQUE INDEX UX_RolePermission_Id_Current
    ON authz.RolePermission(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RolePermission_TenantId
    ON authz.RolePermission(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The RolePermission domain -- names the implementation that holds each RolePermission.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'RolePermission';
GO
