-- The GlossaryTerm domain: Id, Name, Domain and Implementation, plus the fields a list of terms filters on and
-- shows (Definition, CategoryId, Owner, StandsFor, IsApproved), so a page of terms, a search of their text and a
-- narrowing by acronym, approval or category read this table alone. They live here and only here: reading a term
-- stamps them onto its implementation, and saving one whose values differ writes a new version of this row from
-- them (FDW-2336). Everything else a GlossaryTerm is lives on catalog.GlossaryTermConfiguration, reached through
-- this row.
CREATE TABLE catalog.GlossaryTerm
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,Definition          VARCHAR(2000)     NOT NULL
        -- CategoryId cites the logical Id of the catalog.Category node (of the Glossary type) the term sits under (FDW-1466); NULL when it sits
        -- under none. No foreign key: a category is re-versioned on write, so its Id repeats across versions.
        ,CategoryId          UNIQUEIDENTIFIER   NULL
        ,Owner               VARCHAR(256)      NOT NULL
        -- An acronym is a glossary term that states what it stands for (FDW-1682); IsApproved says whether the list holds it as approved.
        -- Both are NULL for a term that is not an acronym. An acronym states both.
        ,StandsFor           VARCHAR(200)      NULL
        ,IsApproved          BIT                NULL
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
        ,CONSTRAINT PK_GlossaryTerm PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GlossaryTerm_Id
    ON catalog.GlossaryTerm(Id);
GO

CREATE INDEX IX_GlossaryTerm_IsCurrent
    ON catalog.GlossaryTerm(IsCurrent);
GO

CREATE INDEX IX_GlossaryTerm_IsDeleted
    ON catalog.GlossaryTerm(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GlossaryTerm_Name_Tenant_Current
    ON catalog.GlossaryTerm([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GlossaryTerm_Name_Global_Current
    ON catalog.GlossaryTerm([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GlossaryTerm_Id_Current
    ON catalog.GlossaryTerm(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GlossaryTerm_CategoryId
    ON catalog.GlossaryTerm(CategoryId);
GO

CREATE INDEX IX_GlossaryTerm_Owner
    ON catalog.GlossaryTerm(Owner);
GO

CREATE INDEX IX_GlossaryTerm_TenantId
    ON catalog.GlossaryTerm(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The GlossaryTerm domain -- names the implementation that holds each GlossaryTerm, and carries the fields a list of terms filters on and shows.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'GlossaryTerm';
GO
