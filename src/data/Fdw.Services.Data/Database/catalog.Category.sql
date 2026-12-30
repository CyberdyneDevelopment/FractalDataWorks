-- The Category domain (FDW-1270, FDW-1465): one node of a category tree. Implementation is the category's TYPE: DataSet, a category the
-- platform defines for organising data sets, Glossary, for glossary terms, or Custom, a category an administrator created at runtime. A category is made of
-- categories: ParentCategoryId cites the node it sits under, so a top-level node with nodes under it, at any depth, is one named hierarchy
-- (Subject area > Football > NFL; Business unit > Finance > Loans). Replaces the flat data.DataSetCategory table, which nothing read.
-- Id, Name, Domain and Implementation are what every domain has; the rest is what a list of the tree shows, so the whole tree reads
-- from this table alone in one query.
-- A category's description is not a column here (FDW-6815): it is a row of catalog.Description under the description type CatalogCategory, which the
-- provider fills for every page of this table it reads, so the tree is still one query here and one read of the descriptions.
-- Who may see and change which: a row owned by the global tenant is readable by every tenant and writable only from the global tenant
-- (a platform administrator), a row owned by a tenant is that tenant's (a tenant administrator). That is the tenant policy on this
-- table; nothing here adds to it.
-- Name is the node's own stable identifier (a slug such as "nfl"), unique per tenant, because the domain provider reads, saves and
-- deletes a member by name alone and a route names a node by it. DisplayName is what a person reads and may repeat under different
-- parents.
-- ParentCategoryId cites the logical Id of the parent node, as data.VariationDataSetConfiguration.ParentVariationId does, and is NULL for a top-level
-- node. It has no foreign key: the domain row is re-versioned on write when a listed field changes, so Id repeats across versions and
-- is unique only among current rows (UX_Category_Id_Current). The API checks that a parent exists before a child is written, that a
-- move makes no cycle, and that a node is not retired while a child or a thing that cites it exists.
CREATE TABLE catalog.Category
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,DisplayName         VARCHAR(200)      NOT NULL
        ,ParentCategoryId    UNIQUEIDENTIFIER   NULL
        ,CreatedAt           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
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
        ,CONSTRAINT CK_Category_NotItsOwnParent CHECK (ParentCategoryId IS NULL OR ParentCategoryId <> Id)
        ,CONSTRAINT PK_Category PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Category_Id
    ON catalog.Category(Id);
GO

CREATE INDEX IX_Category_IsCurrent
    ON catalog.Category(IsCurrent);
GO

CREATE INDEX IX_Category_IsDeleted
    ON catalog.Category(IsDeleted);
GO

CREATE INDEX IX_Category_Implementation
    ON catalog.Category(Implementation);
GO

CREATE UNIQUE INDEX UX_Category_Name_Tenant_Current
    ON catalog.Category([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Category_Name_Global_Current
    ON catalog.Category([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Category_Id_Current
    ON catalog.Category(Id)
    WHERE IsCurrent = 1;
GO

-- Why: the children of a node are listed, and a node is not retired while one cites it as its parent.
CREATE INDEX IX_Category_ParentCategoryId
    ON catalog.Category(ParentCategoryId)
    WHERE ParentCategoryId IS NOT NULL;
GO

CREATE INDEX IX_Category_TenantId
    ON catalog.Category(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Category domain: one node of a category tree, whose implementation is its type (DataSet, Glossary or Custom), with its display name and parent (FDW-1465); its description is a row of catalog.Description (FDW-6815).',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'Category';
GO
