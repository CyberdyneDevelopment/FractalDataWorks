-- The GlossaryTerm implementation: what a GlossaryTerm carries beyond the fields its list shows. Reached only through its domain row --
-- GlossaryTermRowId is the foreign key to the domain row; the implementation carries no Id of its own. Definition, CategoryId,
-- Owner, StandsFor and IsApproved live on catalog.GlossaryTerm (FDW-2336).
CREATE TABLE catalog.GlossaryTermConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,GlossaryTermRowId  INT                NOT NULL
        ,Formula            VARCHAR(1000)     NULL
        ,Steward            VARCHAR(256)      NULL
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
        ,CONSTRAINT FK_GlossaryTermConfiguration_GlossaryTerm FOREIGN KEY (GlossaryTermRowId) REFERENCES catalog.GlossaryTerm(RowId)
        ,CONSTRAINT PK_GlossaryTermConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_GlossaryTermConfiguration_Id
    ON catalog.GlossaryTermConfiguration(Id);
GO

CREATE INDEX IX_GlossaryTermConfiguration_IsCurrent
    ON catalog.GlossaryTermConfiguration(IsCurrent);
GO

CREATE INDEX IX_GlossaryTermConfiguration_IsDeleted
    ON catalog.GlossaryTermConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GlossaryTermConfiguration_GlossaryTermRowId_Current
    ON catalog.GlossaryTermConfiguration(GlossaryTermRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GlossaryTermConfiguration_TenantId
    ON catalog.GlossaryTermConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by GlossaryTermRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GlossaryTermConfiguration_GlossaryTermRowId
    ON catalog.GlossaryTermConfiguration(GlossaryTermRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The GlossaryTerm configuration.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'GlossaryTermConfiguration';
GO
