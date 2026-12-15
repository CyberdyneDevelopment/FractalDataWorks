-- FDW-1581. The ConnectionGrant domain: Id, Name, Domain and Implementation. A platform administrator grants a tenant a document connection
-- for a purpose: Name is "{GranteeTenantId}:{Purpose}:{ConnectionName}". Everything else a grant is lives on tenant.ConnectionGrantConfiguration,
-- reached through this row. TenantId is the tenant of the writing session, as on every configuration table; the tenant GRANTED the
-- connection is GranteeTenantId on the implementation. security.TenantPolicy covers it (FDW-9426): a read goes through
-- fn_TenantFilter on TenantId, the writing session's tenant, and only the platform administrator writes it (fn_SharedWriteFilter);
-- its configuration is read by its grantee (fn_TenantFilter on GranteeTenantId). This row's policy does not narrow a read to the
-- grantee, so a list still filters on the grantee itself.
CREATE TABLE tenant.ConnectionGrant
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(400)      NOT NULL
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
        ,CONSTRAINT PK_ConnectionGrant PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ConnectionGrant_Id
    ON tenant.ConnectionGrant(Id);
GO

CREATE INDEX IX_ConnectionGrant_IsCurrent
    ON tenant.ConnectionGrant(IsCurrent);
GO

CREATE INDEX IX_ConnectionGrant_IsDeleted
    ON tenant.ConnectionGrant(IsDeleted);
GO

-- Why: a connection is granted to a tenant for a purpose once.
CREATE UNIQUE INDEX UX_ConnectionGrant_Name_Current
    ON tenant.ConnectionGrant([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_ConnectionGrant_Id_Current
    ON tenant.ConnectionGrant(Id)
    WHERE IsCurrent = 1;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ConnectionGrant domain -- names the implementation that holds each ConnectionGrant.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'ConnectionGrant';
GO
