-- Sub-type configuration table for Lookup-type operations, named to match its own
-- PipelineTransform* FK columns and the PipelineTransformConfiguration C# type (FDW-717).
-- FK renamed to PipelineTransformRowId/PipelineTransformRowId (FDW-556) to match the generator-derived
-- cascade FK for PipelineTransformConfiguration. One row
-- per brought-across lookup column (LookupValueField); JoinType selects Inner/Left semantics.
CREATE TABLE pipe.PipelineTransformLookup
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,PipelineTransformRowId     INT   NOT NULL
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
        ,CONSTRAINT FK_PipelineTransformLookup_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT CK_PipelineTransformLookup_DataStore CHECK (
            (LookupDataStoreName IS NULL AND LookupDataStorePath IS NULL AND LookupContainerName IS NULL)
            OR (LookupDataStoreName IS NOT NULL AND LookupDataStorePath IS NOT NULL AND LookupContainerName IS NOT NULL
                AND LookupDataSet = ''))
        ,CONSTRAINT PK_PipelineTransformLookup PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformLookup_Id
    ON pipe.PipelineTransformLookup(Id);
GO

CREATE INDEX IX_PipelineTransformLookup_IsCurrent
    ON pipe.PipelineTransformLookup(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformLookup_IsDeleted
    ON pipe.PipelineTransformLookup(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformLookup_PipelineTransformRowId
    ON pipe.PipelineTransformLookup(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformLookup_Id_Current
    ON pipe.PipelineTransformLookup(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformLookup_TenantId
    ON pipe.PipelineTransformLookup(TenantId);
GO
