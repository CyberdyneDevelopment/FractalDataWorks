-- The Custom implementation of Category: a category an administrator creates at runtime, for whatever they choose to organise. A category carries nothing beyond the fields a list of the tree shows, and those live
-- on catalog.Category (FDW-1465), so this row holds only the key to its domain row, like data.VariationDataSetConfiguration.
-- Reached only through its domain row -- CategoryRowId is the foreign key to it; the implementation carries no Id of its own.
CREATE TABLE catalog.CustomCategoryConfiguration
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,CategoryRowId           INT                NOT NULL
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
        ,CONSTRAINT FK_CustomCategoryConfiguration_Category FOREIGN KEY (CategoryRowId) REFERENCES catalog.Category(RowId)
        ,CONSTRAINT PK_CustomCategoryConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_CustomCategoryConfiguration_IsCurrent
    ON catalog.CustomCategoryConfiguration(IsCurrent);
GO

CREATE INDEX IX_CustomCategoryConfiguration_IsDeleted
    ON catalog.CustomCategoryConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_CustomCategoryConfiguration_CategoryRowId_Current
    ON catalog.CustomCategoryConfiguration(CategoryRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_CustomCategoryConfiguration_TenantId
    ON catalog.CustomCategoryConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by CategoryRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_CustomCategoryConfiguration_CategoryRowId
    ON catalog.CustomCategoryConfiguration(CategoryRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Custom implementation of Category: only the key to its domain row (FDW-1465).',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'CustomCategoryConfiguration';
GO
