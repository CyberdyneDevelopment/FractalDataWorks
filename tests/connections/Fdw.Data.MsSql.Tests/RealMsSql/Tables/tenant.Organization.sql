-- A copy of the table reference-servicetypes ships (FdwReferenceMultitenancy.Sql.Registration, Database/tenant.Organization.sql), for the tests of this project only (FDW-9987): this
-- repository does not hold that script, and a tenant's save, delete and restore are tested beside the organizations that belong to it. Its columns, keys and unique indexes
-- are the shipped ones; the extended properties and the plain indexes are left out.
CREATE TABLE tenant.Organization
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL
        ,Slug                VARCHAR(100)      NOT NULL
        ,IsDefault           BIT                NOT NULL DEFAULT 0
        ,IsAdminOrg          BIT                NOT NULL DEFAULT 0
        ,IsActive            BIT                NOT NULL DEFAULT 1
        ,DefaultWorkspaceId  UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_Organization PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Organization_Id
    ON tenant.Organization(Id);
GO

CREATE UNIQUE INDEX UX_Organization_Id_Current
    ON tenant.Organization(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Organization_TenantId_Slug_Current
    ON tenant.Organization(TenantId, Slug)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Organization_TenantId_Name_Current
    ON tenant.Organization(TenantId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Organization_TenantId_Default_Current
    ON tenant.Organization(TenantId)
    WHERE IsDefault = 1 AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Organization_TenantId_Admin_Current
    ON tenant.Organization(TenantId)
    WHERE IsAdminOrg = 1 AND IsCurrent = 1 AND IsDeleted = 0;
GO
