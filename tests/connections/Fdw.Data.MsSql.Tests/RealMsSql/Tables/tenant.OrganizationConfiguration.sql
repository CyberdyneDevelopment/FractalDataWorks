-- A copy of the table reference-servicetypes ships (FdwReferenceMultitenancy.Sql.Registration, Database/tenant.OrganizationConfiguration.sql), for the tests of this project only (FDW-9987): this
-- repository does not hold that script, and a tenant's save, delete and restore are tested beside the organizations that belong to it. Its columns, keys and unique indexes
-- are the shipped ones; the extended properties and the plain indexes are left out.
CREATE TABLE tenant.OrganizationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,OrganizationRowId   INT                NOT NULL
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
        ,CONSTRAINT FK_OrganizationConfiguration_Organization FOREIGN KEY (OrganizationRowId) REFERENCES tenant.Organization(RowId)
        ,CONSTRAINT PK_OrganizationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_OrganizationConfiguration_OrganizationRowId_Current
    ON tenant.OrganizationConfiguration(OrganizationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationConfiguration_OrganizationRowId
    ON tenant.OrganizationConfiguration(OrganizationRowId);
GO
