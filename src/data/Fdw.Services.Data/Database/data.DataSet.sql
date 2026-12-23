-- The DataSet domain: Id, Name, Domain and Implementation, and the two other names a person reads a data set by: DisplayName and
-- Abbreviation (FDW-6129). They are the fields a list of data sets filters on and shows, so a page, a search of their text and a count are
-- one read of this table; they sit beside Name and are not on the kind's table any more than Name is. Everything else a DataSet is lives on
-- the table of its implementation (data.SimpleDataSetConfiguration, data.CompoundDataSetConfiguration, data.FederatedDataSetConfiguration,
-- data.GraphDataSetConfiguration or data.VariationDataSetConfiguration), reached through this row. The kind tables' own DisplayName and
-- Abbreviation columns stay until the release that removes them; nothing reads them (the domain row's are stamped onto the data set).
CREATE TABLE data.DataSet
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,DisplayName         VARCHAR(200)      NULL
        ,Abbreviation        VARCHAR(20)       NULL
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
        -- The logical Id of the organization the data set belongs to (FDW-9999); NULL when it belongs to the tenant as a whole. It follows the data set's owner:
        -- the owner's Id when an organization owns it, NULL when a user or a workspace does. DataSetOwners writes both.
        -- It holds no foreign key: an organization has versions, and its Id repeats across them (FDW-9990).
        ,OrganizationId      UNIQUEIDENTIFIER   NULL
        ,CONSTRAINT PK_DataSet PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSet_Id
    ON data.DataSet(Id);
GO

CREATE INDEX IX_DataSet_IsCurrent
    ON data.DataSet(IsCurrent);
GO

CREATE INDEX IX_DataSet_IsDeleted
    ON data.DataSet(IsDeleted);
GO

-- FDW-9999: a list narrowed to one organization.
CREATE INDEX IX_DataSet_OrganizationId
    ON data.DataSet(OrganizationId);
GO

CREATE UNIQUE INDEX UX_DataSet_Name_Tenant_Current
    ON data.DataSet([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataSet_Name_Global_Current
    ON data.DataSet([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why filtered: a domain row is versioned on write like any other, so a change to a list field (DisplayName, Abbreviation) retires the row and
-- writes a new one under the same Id; Id is unique among current rows only. A citation (a {X}Id column on another table) holds no foreign key to
-- it, because a foreign key needs an Id that is unique across versions (as catalog.GlossaryTerm and catalog.Category state): the API checks
-- that the data set a citation names exists before it writes it, and refuses to retire a data set something still cites.
CREATE UNIQUE INDEX UX_DataSet_Id_Current
    ON data.DataSet(Id)
    WHERE IsCurrent = 1;
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DataSet domain -- names the implementation that holds each DataSet.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataSet';
GO
