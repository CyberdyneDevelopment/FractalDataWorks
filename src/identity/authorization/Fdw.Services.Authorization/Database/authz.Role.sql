-- The Role domain: Id, Name, Domain and Implementation, plus the fields a list of roles shows
-- (DisplayName, IsTenantScoped, CreatedAt; the description is a row of catalog.Description since FDW-6208), so a list reads this table alone. They live
-- here and only here: reading a role stamps them onto its implementation, and saving one whose values
-- differ writes a new version of this row from them (FDW-978, FDW-1002). Everything else a Role is
-- lives on authz.RoleConfiguration, reached through this row.
-- CreatedAt is the role's creation time, carried across versions; the audit CreateDate below is the
-- version's.
CREATE TABLE authz.Role
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,DisplayName         VARCHAR(200)      NULL
        ,IsTenantScoped      BIT                NOT NULL
        ,CreatedAt           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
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
        ,CONSTRAINT PK_Role PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Role_Id
    ON authz.Role(Id);
GO

CREATE INDEX IX_Role_IsCurrent
    ON authz.Role(IsCurrent);
GO

CREATE INDEX IX_Role_IsDeleted
    ON authz.Role(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Role_Name_Current
    ON authz.Role([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Role_Id_Current
    ON authz.Role(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Role_TenantId
    ON authz.Role(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Role domain -- names the implementation that holds each Role.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'Role';
GO
