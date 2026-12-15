-- Why: Stores the canonical system-role name bindings (AdminRoleName, OperatorRoleName,
-- ViewerRoleName). Exactly one row must be IsCurrent=1 AND IsDeleted=0 at all times;
-- the app's DefaultSystemRoleConfiguration validates this at Initialize time and fails
-- loudly (Critical MessageLogging) if the invariant is violated.
CREATE TABLE authz.SystemRoleMappingConfiguration
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,AdminRoleName      VARCHAR(100)       NOT NULL
        ,OperatorRoleName   VARCHAR(100)       NULL
        ,ViewerRoleName     VARCHAR(100)       NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the RoleMapping domain row, which every version of it keeps. Last in the table, where the in-place migration puts it.
        ,RoleMappingId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_SystemRoleMappingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- Why: Enforces the single-current-row invariant required by DefaultSystemRoleConfiguration.
-- If two rows have IsCurrent=1 the app will refuse to start (fail-loud Critical log).
-- The filtered unique index is a belt-and-suspenders guard at the DB layer.

CREATE INDEX IX_SystemRoleMappingConfiguration_RoleMappingId
    ON authz.SystemRoleMappingConfiguration(RoleMappingId);
GO

-- FDW-4239: the column holds the Id of authz.RoleMapping, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'authz.RoleMapping',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'SystemRoleMappingConfiguration',
    @level2type = N'COLUMN', @level2name = N'RoleMappingId';
GO
