-- The GlossaryTermVersion domain: a version of a glossary term held at a place (FDW-2331), as a data set variation is held by its owner.
-- A term's own row, catalog.GlossaryTerm, is the version every caller of the tenant sees by its name, and a name finds exactly one row,
-- so another version of the same term cannot share it: it is its own row, here, pointing at the base term. The place is a tenant,
-- an organization or a workspace (ScopeKind and ScopeId); a term has at most one version per place.
-- BaseTermId and ScopeId cite logical Ids with no foreign key, as every citation does: the domain row is re-versioned on write, so
-- the same Id is on the retired version and the current one. Name is the term's name joined to the place, so it is unique per place;
-- TermName is the plain name of the term the version belongs to.
-- Definition and Owner live here and only here, as they do on catalog.GlossaryTerm, so a list of versions reads this table alone.
-- Everything else a version carries lives on catalog.GlossaryTermVersionConfiguration, reached through this row.
CREATE TABLE catalog.GlossaryTermVersion
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(512)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,BaseTermId          UNIQUEIDENTIFIER   NOT NULL
        ,TermName            VARCHAR(256)      NOT NULL
        ,ScopeKind           VARCHAR(20)       NOT NULL
        ,ScopeId             UNIQUEIDENTIFIER   NOT NULL
        ,Definition          VARCHAR(2000)     NOT NULL
        ,Owner               VARCHAR(256)      NOT NULL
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
        ,CONSTRAINT PK_GlossaryTermVersion PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GlossaryTermVersion_Id
    ON catalog.GlossaryTermVersion(Id);
GO

CREATE INDEX IX_GlossaryTermVersion_IsCurrent
    ON catalog.GlossaryTermVersion(IsCurrent);
GO

CREATE INDEX IX_GlossaryTermVersion_IsDeleted
    ON catalog.GlossaryTermVersion(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GlossaryTermVersion_Id_Current
    ON catalog.GlossaryTermVersion(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_GlossaryTermVersion_Name_Tenant_Current
    ON catalog.GlossaryTermVersion([Name], TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GlossaryTermVersion_Base_Scope_Tenant_Current
    ON catalog.GlossaryTermVersion(BaseTermId, ScopeKind, ScopeId, TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GlossaryTermVersion_BaseTermId
    ON catalog.GlossaryTermVersion(BaseTermId);
GO

CREATE INDEX IX_GlossaryTermVersion_ScopeId
    ON catalog.GlossaryTermVersion(ScopeId);
GO

CREATE INDEX IX_GlossaryTermVersion_TenantId
    ON catalog.GlossaryTermVersion(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A version of a glossary term held at a tenant, organization or workspace.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'GlossaryTermVersion';
GO
