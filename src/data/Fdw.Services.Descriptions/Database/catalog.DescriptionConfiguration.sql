-- The Description implementation: the text. Reached only through its domain row -- DescriptionRowId is the foreign key to the domain
-- row; the implementation carries no Id of its own. The text is never empty: a thing with no description has no row.
CREATE TABLE catalog.DescriptionConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DescriptionRowId    INT                NOT NULL
        ,[Text]              VARCHAR(MAX)      NOT NULL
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
        ,CONSTRAINT FK_DescriptionConfiguration_Description FOREIGN KEY (DescriptionRowId) REFERENCES catalog.Description(RowId)
        ,CONSTRAINT PK_DescriptionConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_DescriptionConfiguration_Text CHECK (LEN([Text]) > 0)
    );
GO

CREATE INDEX IX_DescriptionConfiguration_IsCurrent
    ON catalog.DescriptionConfiguration(IsCurrent);
GO

CREATE INDEX IX_DescriptionConfiguration_IsDeleted
    ON catalog.DescriptionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DescriptionConfiguration_DescriptionRowId_Current
    ON catalog.DescriptionConfiguration(DescriptionRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DescriptionConfiguration_TenantId
    ON catalog.DescriptionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DescriptionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DescriptionConfiguration_DescriptionRowId
    ON catalog.DescriptionConfiguration(DescriptionRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Description configuration: the text.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'DescriptionConfiguration';
GO
