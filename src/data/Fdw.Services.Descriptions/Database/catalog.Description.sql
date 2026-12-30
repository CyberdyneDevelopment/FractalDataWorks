-- The Description domain (FDW-6116): Id, Name, Domain and Implementation, plus the four parts of the key that a read, a list and a search name.
-- One row is one PART of one text of one sub-type about one thing in one language. A text no longer than the part length (a setting of the descriptions service type,
-- never a literal) is one row, Ordinal 1; a longer one is stored as parts, Ordinal 1, 2, 3 ... in reading order, and a read joins them into the one text, so nothing
-- above the descriptions service sees a part. The text of a part is on this row (Text, below) and on catalog.DescriptionConfiguration, reached through this row; the
-- save writes both from one value. A save replaces ALL the parts of the description: fewer parts than before leaves no higher Ordinal behind.
-- For the domains whose Description column FDW-6208 removed (data sets and their fields, tags, workspaces, and calculations as they land) this table is the ONLY home of
-- the text: the record's Description member is filled from it on every read. A domain not yet moved still has its own column, and this table is a copy of it that its
-- provider writes in the same save.
-- Nothing but the owning domain's provider (through the descriptions service) writes a row.
-- DescriptionType is the name of a DescriptionTypes option and DescriptionSubType the name of a DescriptionSubTypes option. Both lists are
-- TypeCollections that other domains add to, so no CHECK names them. ThingId is the logical Id of the thing described. Language is a language
-- tag; the language of today's text is the server setting DescriptionLanguage, and a second language is more rows, never a table change.
-- ThingName is the name of the thing described, and OwnerName and OwnerId the name and the logical Id of its owner when it is a child (a data set field's
-- data set), copied at the same save as the text, so a search names its hits from this table alone. The owner's Id is how the descriptions of a data set's
-- fields are found when the data set is saved again or deleted: a field's own Id is only as stable as the caller makes it. The owning domain's provider
-- writes all three on every save of the thing, so a rename reaches the row at the next save.
-- ThingName holds 500 characters (FDW-6589), the longest name a described thing has: a data store's path (data.DataPath.Name is VARCHAR(500)).
-- Text is the text, copied here from catalog.DescriptionConfiguration at the same save: a list is answered from this table alone, so the text a search
-- finds is a column of it (FDW-6123), as authz.Permission carries its Description. The implementation row keeps its own Text; the save writes both from one value.
-- Name is the key written as text, "{DescriptionType}/{DescriptionSubType}/{ThingId}/{Language}/{Ordinal}", so one read by Name is one read of one part and the
-- unique indexes below are the one-current-row-per-key rule. The service builds it; nothing else writes it. Ordinal has no default: the writer states it, and so
-- does every script and seed that inserts here.
CREATE TABLE catalog.Description
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(300)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,DescriptionType     VARCHAR(100)      NOT NULL
        ,DescriptionSubType  VARCHAR(100)      NOT NULL
        ,ThingId             UNIQUEIDENTIFIER   NOT NULL
        ,Language            VARCHAR(35)       NOT NULL
        ,Ordinal             INT                NOT NULL
        ,ThingName           VARCHAR(500)      NOT NULL
        ,OwnerName           VARCHAR(300)      NULL
        ,OwnerId             UNIQUEIDENTIFIER   NULL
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
        ,CONSTRAINT PK_Description PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_Description_Text CHECK (LEN([Text]) > 0)
        ,CONSTRAINT CK_Description_Ordinal CHECK (Ordinal >= 1)
    );
GO

-- FDW-9487: the configuration providers read this table by Name under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_Description_Name
    ON catalog.Description(Name);
GO

CREATE INDEX IX_Description_Id
    ON catalog.Description(Id);
GO

CREATE INDEX IX_Description_IsCurrent
    ON catalog.Description(IsCurrent);
GO

CREATE INDEX IX_Description_IsDeleted
    ON catalog.Description(IsDeleted);
GO

CREATE INDEX IX_Description_TenantId
    ON catalog.Description(TenantId);
GO

-- Why: the read of every text of one thing, and the list of one type, are the two reads the routes make.
CREATE INDEX IX_Description_Type_Thing
    ON catalog.Description(DescriptionType, ThingId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: the descriptions of the children of one owner are found, replaced and removed by the owner's Id.
CREATE INDEX IX_Description_Owner
    ON catalog.Description(OwnerId, DescriptionType)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND OwnerId IS NOT NULL;
GO

-- Why: one current row per key within a tenant. The comparison follows the database collation, which is case-insensitive. Name carries the Ordinal, and so does the
-- second index, which states the key as its columns: one current row per type, sub-type, thing, language and part.
CREATE UNIQUE INDEX UX_Description_TenantId_Name_Current
    ON catalog.Description(TenantId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Description_TenantId_Key_Current
    ON catalog.Description(TenantId, DescriptionType, DescriptionSubType, ThingId, Language, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Description domain -- one part of one text about one thing in one language, keyed by description type, sub-type, thing Id, language and part (Ordinal).',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'Description';
GO
