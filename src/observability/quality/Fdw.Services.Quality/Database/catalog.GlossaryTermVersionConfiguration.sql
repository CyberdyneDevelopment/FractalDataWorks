-- The GlossaryTermVersion implementation: what a version of a glossary term carries beyond the fields its list shows. Reached only through
-- its domain row -- GlossaryTermVersionRowId is the foreign key to the domain row; the implementation carries no Id of its own.
-- Definition and Owner live on catalog.GlossaryTermVersion, as they do for a term (FDW-2336).
CREATE TABLE catalog.GlossaryTermVersionConfiguration
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,Id                        UNIQUEIDENTIFIER   NOT NULL
        ,GlossaryTermVersionRowId  INT                NOT NULL
        ,Formula                   VARCHAR(1000)     NULL
        ,Steward                   VARCHAR(256)      NULL
        ,TenantId                  UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GlossaryTermVersionConfiguration_GlossaryTermVersion FOREIGN KEY (GlossaryTermVersionRowId) REFERENCES catalog.GlossaryTermVersion(RowId)
        ,CONSTRAINT PK_GlossaryTermVersionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_GlossaryTermVersionConfiguration_Id
    ON catalog.GlossaryTermVersionConfiguration(Id);
GO

CREATE INDEX IX_GlossaryTermVersionConfiguration_IsCurrent
    ON catalog.GlossaryTermVersionConfiguration(IsCurrent);
GO

CREATE INDEX IX_GlossaryTermVersionConfiguration_IsDeleted
    ON catalog.GlossaryTermVersionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GlossaryTermVersionConfiguration_GlossaryTermVersionRowId_Current
    ON catalog.GlossaryTermVersionConfiguration(GlossaryTermVersionRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GlossaryTermVersionConfiguration_TenantId
    ON catalog.GlossaryTermVersionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by GlossaryTermVersionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GlossaryTermVersionConfiguration_GlossaryTermVersionRowId
    ON catalog.GlossaryTermVersionConfiguration(GlossaryTermVersionRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The GlossaryTermVersion configuration.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'GlossaryTermVersionConfiguration';
GO
