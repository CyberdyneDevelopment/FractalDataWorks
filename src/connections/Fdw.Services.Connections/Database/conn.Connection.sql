CREATE TABLE conn.Connection
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,Environment         VARCHAR(50)       NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Why the last column (FDW-9302): the platform administrator who stated the connection's external credential reference (a secret manager and key the platform did not mint). A stored
        -- reference with no stamp is refused when the connection is opened; the stamp is written only from an administrator's own create or update. The column is added last so the guarded upgrade
        -- script (scripts/migrations/FDW-9302.sql) is an ALTER TABLE ... ADD that leaves every existing row as it is.
        ,SecretReferenceStatedBy UNIQUEIDENTIFIER NULL
        -- The logical Id of the organization the connection belongs to (FDW-9999); NULL when it belongs to the tenant as a whole. A change writes a new version of the row.
        -- It holds no foreign key: an organization has versions, and its Id repeats across them (FDW-9990).
        ,OrganizationId      UNIQUEIDENTIFIER   NULL
        -- Why not SchemaDiscovery/HealthCheck* here (FDW-805): a domain row carries identity and the list fields its domain declares
        -- (see Fdw.Configuration.DomainConfiguration) -- IConnectionImplementationConfiguration reads these from the composed
        -- IMPLEMENTATION object, and the domain provider's generic Save() writes Id/Name/Domain/Implementation onto this table and
        -- the list fields of ConnectionDomainConfiguration, which are Environment (FDW-8168), SecretReferenceStatedBy (FDW-9302) and OrganizationId (FDW-9999). The opt-in belongs on each typed body
        -- (conn.MsSqlConnectionConfiguration etc.), duplicated across all five since every connection type is health-checked and
        -- discovered the same way.
        ,CONSTRAINT PK_Connection PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Connection_Id
    ON conn.Connection(Id);
GO

CREATE INDEX IX_Connection_IsCurrent
    ON conn.Connection(IsCurrent);
GO

CREATE INDEX IX_Connection_IsDeleted
    ON conn.Connection(IsDeleted);
GO

CREATE INDEX IX_Connection_Implementation
    ON conn.Connection(Implementation);
GO

-- Why among current rows only (FDW-8397): a domain row is versioned on write, like every domain row whose domain declares a list field. A change to Environment
-- (FDW-8168) retires the row and writes a new one under the same Id, so Id repeats across versions. A filtered index cannot be referenced, so a citation of
-- a connection (a {X}Id column on another table) holds no foreign key; the API checks the connection exists (Citation.Of("conn.Connection"), or the route that
-- resolves the connection by name). IX_Connection_Id above keeps a lookup by Id indexed.
CREATE UNIQUE INDEX UX_Connection_Id_Current
    ON conn.Connection(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Connection_Name_Tenant_Current
    ON conn.Connection([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Connection_Name_Global_Current
    ON conn.Connection([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- One shared row of a name (FDW-10935): a tenant without its own row reads the shared one, and nothing orders two. The global, default and system tenant.
CREATE UNIQUE INDEX UX_Connection_Name_Shared_Current
    ON conn.Connection([Name])
    WHERE TenantId IN ('FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE', 'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD') AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Connection_TenantId
    ON conn.Connection(TenantId);
GO

-- FDW-9999: a list narrowed to one organization.
CREATE INDEX IX_Connection_OrganizationId
    ON conn.Connection(OrganizationId);
GO
