-- FDW-1581. The ConnectionGrant implementation: the tenant granted, the connection (by its name), the purpose it is granted for
-- (for example Documents), an optional folder the grant is narrowed to, and whether the tenant may register its own connections for the
-- purpose. Reached only through its domain row.
CREATE TABLE tenant.ConnectionGrantConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,ConnectionGrantRowId INT                NOT NULL
        ,GranteeTenantId       UNIQUEIDENTIFIER   NOT NULL
        ,ConnectionName        VARCHAR(256)      NOT NULL
        ,Purpose               VARCHAR(100)      NOT NULL
        ,FolderPath            VARCHAR(500)       NULL
        ,MayRegisterOwn        BIT                NOT NULL DEFAULT 0
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ConnectionGrantConfiguration_ConnectionGrant FOREIGN KEY (ConnectionGrantRowId) REFERENCES tenant.ConnectionGrant(RowId)
        ,CONSTRAINT PK_ConnectionGrantConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ConnectionGrantConfiguration_IsCurrent
    ON tenant.ConnectionGrantConfiguration(IsCurrent);
GO

CREATE INDEX IX_ConnectionGrantConfiguration_IsDeleted
    ON tenant.ConnectionGrantConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ConnectionGrantConfiguration_ConnectionGrantRowId_Current
    ON tenant.ConnectionGrantConfiguration(ConnectionGrantRowId)
    WHERE IsCurrent = 1;
GO

-- Why: a tenant holds one grant per connection and purpose.
CREATE UNIQUE INDEX UX_ConnectionGrantConfiguration_Grantee_Purpose_Connection_Current
    ON tenant.ConnectionGrantConfiguration(GranteeTenantId, Purpose, ConnectionName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionGrantRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConnectionGrantConfiguration_ConnectionGrantRowId
    ON tenant.ConnectionGrantConfiguration(ConnectionGrantRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ConnectionGrant configuration.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'ConnectionGrantConfiguration';
GO
