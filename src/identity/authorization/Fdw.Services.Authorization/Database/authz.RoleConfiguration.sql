-- The Role implementation: what a Role carries beyond the fields its list shows. Reached only through
-- its domain row -- RoleId is the Id of the domain row (FDW-4239); the implementation carries no Id of
-- its own. DisplayName and IsTenantScoped live on authz.Role (FDW-1002); the description is a row of catalog.Description (FDW-6208).
CREATE TABLE authz.RoleConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,TenantRowId      INT   NULL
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
        ,CONSTRAINT FK_RoleConfiguration_Tenants FOREIGN KEY (TenantRowId) REFERENCES tenant.Tenants(RowId)
        -- FDW-4239: the Id of the Role domain row, which every version of it keeps. Last in the table, where the in-place migration puts it.
        ,RoleId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_RoleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TenantRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_RoleConfiguration_TenantRowId
    ON authz.RoleConfiguration(TenantRowId);
GO

CREATE INDEX IX_RoleConfiguration_IsCurrent
    ON authz.RoleConfiguration(IsCurrent);
GO

CREATE INDEX IX_RoleConfiguration_IsDeleted
    ON authz.RoleConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_RoleConfiguration_RoleId_Current
    ON authz.RoleConfiguration(RoleId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RoleConfiguration_TenantId
    ON authz.RoleConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by RoleId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RoleConfiguration_RoleId
    ON authz.RoleConfiguration(RoleId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Role configuration.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'RoleConfiguration';
GO

-- FDW-4239: the column holds the Id of authz.Role, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'authz.Role',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'RoleConfiguration',
    @level2type = N'COLUMN', @level2name = N'RoleId';
GO
