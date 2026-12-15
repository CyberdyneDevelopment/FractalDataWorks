-- FDW-1581. The ConnectionAssignment domain: Id, Name, Domain and Implementation. A tenant administrator assigns one of the tenant's
-- granted connections to an organization for a purpose: Name is "{OrganizationId}:{Purpose}", or "{OrganizationId}:{Purpose}:{Id}" for
-- an assignment that superseded another (FDW-3396). Everything else lives on
-- tenant.ConnectionAssignmentConfiguration, reached through this row.
CREATE TABLE tenant.ConnectionAssignment
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT PK_ConnectionAssignment PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ConnectionAssignment_Id
    ON tenant.ConnectionAssignment(Id);
GO

CREATE INDEX IX_ConnectionAssignment_IsCurrent
    ON tenant.ConnectionAssignment(IsCurrent);
GO

CREATE INDEX IX_ConnectionAssignment_IsDeleted
    ON tenant.ConnectionAssignment(IsDeleted);
GO

-- Why: an organization has one assignment per purpose, and finds its store without naming a connection.
CREATE UNIQUE INDEX UX_ConnectionAssignment_Name_Current
    ON tenant.ConnectionAssignment([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_ConnectionAssignment_Id_Current
    ON tenant.ConnectionAssignment(Id)
    WHERE IsCurrent = 1;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ConnectionAssignment domain -- names the implementation that holds each ConnectionAssignment.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'ConnectionAssignment';
GO
