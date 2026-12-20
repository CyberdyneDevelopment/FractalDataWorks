-- The Federated implementation of DataSet: everything a Federated DataSet carries. Reached only through its domain row --
-- DataSetRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE data.FederatedDataSetConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DataSetRowId         INT                NOT NULL
        ,DisplayName          VARCHAR(200)      NULL
        ,Abbreviation         VARCHAR(20)       NULL
        ,Version              VARCHAR(50)       NOT NULL
        ,RecordTypeName       VARCHAR(500)      NULL
        -- CategoryId cites the logical Id of the catalog.Category node (of the DataSet type) the data set sits under (FDW-1473); NULL when it
        -- sits under none. No foreign key: a category is re-versioned on write, so its Id repeats across versions. The API checks the node
        -- exists and refuses to retire a node a data set sits under.
        ,CategoryId           UNIQUEIDENTIFIER   NULL
        ,IsSortable           BIT                NOT NULL
        ,IsFilterable         BIT                NOT NULL
        ,SourceDataSetName    VARCHAR(200)      NULL
        ,FederationStrategy   VARCHAR(100)      NULL
        -- How the data set's sources combine: the name of a SourceCombinations member, Join or Union (FDW-6946). NULL when the data set
        -- states none; a data set with more than one source that states none is refused at save and at read. No default: the owner states it.
        ,SourceCombination    VARCHAR(50)       NULL
        ,Grain                VARCHAR(400)      NULL
        ,ExpectedRowCount     BIGINT             NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId    INT                NOT NULL
        ,OwnerUserId         UNIQUEIDENTIFIER   NULL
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
        ,CONSTRAINT CK_FederatedDataSetConfiguration_Owner CHECK ((OwnerKind IS NULL AND OwnerId IS NULL) OR (OwnerKind IS NOT NULL AND OwnerId IS NOT NULL))
        ,CONSTRAINT FK_FederatedDataSetConfiguration_DataSet FOREIGN KEY (DataSetRowId) REFERENCES data.DataSet(RowId)
        ,CONSTRAINT CK_FederatedDataSetConfiguration_SourceCombination CHECK (SourceCombination IN ('Join', 'Union'))
        ,CONSTRAINT PK_FederatedDataSetConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_FederatedDataSetConfiguration_IsCurrent
    ON data.FederatedDataSetConfiguration(IsCurrent);
GO

CREATE INDEX IX_FederatedDataSetConfiguration_IsDeleted
    ON data.FederatedDataSetConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_FederatedDataSetConfiguration_DataSetRowId_Current
    ON data.FederatedDataSetConfiguration(DataSetRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_FederatedDataSetConfiguration_CategoryId
    ON data.FederatedDataSetConfiguration(CategoryId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataSetRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_FederatedDataSetConfiguration_DataSetRowId
    ON data.FederatedDataSetConfiguration(DataSetRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Federated implementation of DataSet.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'FederatedDataSetConfiguration';
GO
