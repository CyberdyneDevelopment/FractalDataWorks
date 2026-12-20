-- The Graph implementation of DataSet: a data set whose definition is a graph of row components that ends in its fields out
-- (FDW-5286). Nothing is stored for it: reading it runs the graph. Reached only through its domain row -- DataSetRowId is the
-- foreign key to the domain row in data.DataSet; the implementation carries no Id of its own.
-- The fields out are in data.GraphDataSetField. The graph itself (components, links) is in its own child tables.
-- A Graph row with no components is an abstract data set: it has fields and nothing feeding it, and reading it is refused by name.
CREATE TABLE data.GraphDataSetConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DataSetRowId        INT                NOT NULL
        ,DisplayName         VARCHAR(200)      NULL
        ,Abbreviation        VARCHAR(20)       NULL
        ,Version             VARCHAR(50)       NOT NULL
        ,RecordTypeName      VARCHAR(500)      NULL
        -- CategoryId cites the logical Id of the catalog.Category node (of the DataSet type) the data set sits under; NULL when it
        -- sits under none. No foreign key: a category is re-versioned on write, so its Id repeats across versions.
        ,CategoryId          UNIQUEIDENTIFIER   NULL
        ,IsSortable          BIT                NOT NULL
        ,IsFilterable        BIT                NOT NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId    INT                NOT NULL
        ,OwnerUserId         UNIQUEIDENTIFIER   NULL
        -- The component, and the output node of it, that carries the fields out: what the data set returns when it is read. Both NULL while the data
        -- set is abstract; both set once it is bound. Every field out names the same component in FedByComponent.
        ,FieldsOutComponent  VARCHAR(256)      NULL
        ,FieldsOutOutput     VARCHAR(200)      NULL
        -- The federation strategy the data set's reads across stores run under (FDW-6901, FDW-6970); NULL when it states none, so the
        -- FDW-level default applies. No default and no CHECK, as on data.FederatedDataSetConfiguration.
        ,FederationStrategy  VARCHAR(100)      NULL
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
        -- FDW-8784: who owns the data set, as a kind (a name in DataOptionOwnerKinds: User, Workspace or Organization) and the owner's logical id; both NULL for a data set
        -- with no owner. Last in the table so the publish adds them without rebuilding it. OwnerUserId stays, written in step, until a later change drops it. No DEFAULT: nothing guesses an owner.
        ,OwnerKind           VARCHAR(20)       NULL
        ,OwnerId             UNIQUEIDENTIFIER   NULL
        ,CONSTRAINT CK_GraphDataSetConfiguration_FieldsOut CHECK ((FieldsOutComponent IS NULL AND FieldsOutOutput IS NULL) OR (FieldsOutComponent IS NOT NULL AND FieldsOutOutput IS NOT NULL))
        ,CONSTRAINT CK_GraphDataSetConfiguration_Owner CHECK ((OwnerKind IS NULL AND OwnerId IS NULL) OR (OwnerKind IS NOT NULL AND OwnerId IS NOT NULL))
        ,CONSTRAINT FK_GraphDataSetConfiguration_DataSet FOREIGN KEY (DataSetRowId) REFERENCES data.DataSet(RowId)
        ,CONSTRAINT PK_GraphDataSetConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetConfiguration_IsCurrent
    ON data.GraphDataSetConfiguration(IsCurrent);
GO

CREATE INDEX IX_GraphDataSetConfiguration_IsDeleted
    ON data.GraphDataSetConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetConfiguration_DataSetRowId_Current
    ON data.GraphDataSetConfiguration(DataSetRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetConfiguration_CategoryId
    ON data.GraphDataSetConfiguration(CategoryId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataSetRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GraphDataSetConfiguration_DataSetRowId
    ON data.GraphDataSetConfiguration(DataSetRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Graph implementation of DataSet: a data set defined by a graph of row components, read by running it (FDW-5286).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetConfiguration';
GO
