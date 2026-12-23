-- The apps an organization took away from what its tenant has (FDW-9997): an organization gets every app of its tenant except those it has a current row for,
-- so an organization with no row gets them all, and one that took the last app away gets none. TenantId is the organization's tenant. OrganizationId and AppId
-- are durable Ids and not RowIds, because a change to either writes a new row.
CREATE TABLE app.OrganizationAppRemoval
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,OrganizationId      UNIQUEIDENTIFIER   NOT NULL
        ,AppId               UNIQUEIDENTIFIER   NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_OrganizationAppRemoval PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrganizationAppRemoval_Id
    ON app.OrganizationAppRemoval(Id);
GO

CREATE INDEX IX_OrganizationAppRemoval_IsCurrent
    ON app.OrganizationAppRemoval(IsCurrent);
GO

CREATE INDEX IX_OrganizationAppRemoval_IsDeleted
    ON app.OrganizationAppRemoval(IsDeleted);
GO

CREATE INDEX IX_OrganizationAppRemoval_TenantId
    ON app.OrganizationAppRemoval(TenantId);
GO

CREATE UNIQUE INDEX UX_OrganizationAppRemoval_Organization_App_Current
    ON app.OrganizationAppRemoval(OrganizationId, AppId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The apps an organization took away from what its tenant has: one row for each organization and app.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'OrganizationAppRemoval';
GO
