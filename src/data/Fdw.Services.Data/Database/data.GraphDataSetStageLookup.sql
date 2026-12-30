-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformLookup for a component of a stage tool kind; the original's account of the table follows.
-- Sub-type configuration table for Lookup-type operations, named to match its own
-- GraphDataSetStage* FK columns and the GraphDataSetStageConfiguration C# type (FDW-717).
-- FK renamed to GraphDataSetStageRowId/GraphDataSetStageRowId (FDW-556) to match the generator-derived
-- cascade FK for GraphDataSetStageConfiguration. One row
-- per brought-across lookup column (LookupValueField); JoinType selects Inner/Left semantics.
CREATE TABLE data.GraphDataSetStageLookup
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetStageRowId     INT   NOT NULL
        ,[Name]                     VARCHAR(256)       NOT NULL
        ,LookupDataSet              VARCHAR(256)       NOT NULL
        -- A data store container as the lookup source (FDW-1269): the store, the path within it and the container,
        -- addressed as a DataStoreTarget is. All three or none; when they are named LookupDataSet is ''.
        ,LookupDataStoreName        VARCHAR(256)       NULL
        ,LookupDataStorePath        VARCHAR(400)       NULL
        ,LookupContainerName        VARCHAR(256)       NULL
        ,LookupKeyField             VARCHAR(256)       NOT NULL
        ,SourceKeyField             VARCHAR(256)       NOT NULL
        ,OutputFieldPrefix          VARCHAR(100)       NULL
        ,LookupValueField           VARCHAR(256)       NOT NULL
        ,JoinType                   VARCHAR(50)        NOT NULL DEFAULT 'Left'
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetStageLookup_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT CK_GraphDataSetStageLookup_DataStore CHECK (
            (LookupDataStoreName IS NULL AND LookupDataStorePath IS NULL AND LookupContainerName IS NULL)
            OR (LookupDataStoreName IS NOT NULL AND LookupDataStorePath IS NOT NULL AND LookupContainerName IS NOT NULL
                AND LookupDataSet = ''))
        ,CONSTRAINT PK_GraphDataSetStageLookup PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageLookup_Id
    ON data.GraphDataSetStageLookup(Id);
GO

CREATE INDEX IX_GraphDataSetStageLookup_IsCurrent
    ON data.GraphDataSetStageLookup(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageLookup_IsDeleted
    ON data.GraphDataSetStageLookup(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageLookup_GraphDataSetStageRowId
    ON data.GraphDataSetStageLookup(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageLookup_Id_Current
    ON data.GraphDataSetStageLookup(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageLookup_TenantId
    ON data.GraphDataSetStageLookup(TenantId);
GO
