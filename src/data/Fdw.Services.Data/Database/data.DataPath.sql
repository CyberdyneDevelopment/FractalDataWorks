-- data.DataPath: its description is not a column here (FDW-6589). It is a row of catalog.Description under the description type DataPath, owned by the data store,
-- in the language of the caller's tenant; the data store provider writes it on the store's save and fills it on every read that composes it.
CREATE TABLE data.DataPath
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataStoreConfigurationRowId      INT   NOT NULL
        -- As wide as PathValue. For a store built by FDW's generic builder (an Http store) the path's NAME is
        -- its address: GenericDataStoreBuilder hands the container the path's name, and the connection sends
        -- that. An Http request with a field list outgrows 200 characters, and a name that cannot hold what
        -- the builder will send cannot be seeded.
        ,[Name]              VARCHAR(500)      NOT NULL
        -- PathValue, not Path: the POCO property backing this column would shadow System.IO.Path
        -- inside its own type, so Path.Combine(...) there resolves to a string and fails to compile.
        ,PathValue           VARCHAR(500)      NOT NULL DEFAULT ''
        ,PathType            VARCHAR(100)      NOT NULL DEFAULT 'DatabasePath'
        ,SourceDescription   VARCHAR(MAX)      NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId      INT                NOT NULL DEFAULT (470168002)
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataPath_DataStoreConfiguration FOREIGN KEY (DataStoreConfigurationRowId) REFERENCES data.DataStoreConfiguration(RowId)
        ,CONSTRAINT PK_DataPath PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataPath_DataStoreId
    ON data.DataPath(DataStoreConfigurationRowId);
GO

CREATE INDEX IX_DataPath_Id
    ON data.DataPath(Id);
GO

CREATE INDEX IX_DataPath_IsCurrent
    ON data.DataPath(IsCurrent);
GO

CREATE INDEX IX_DataPath_IsDeleted
    ON data.DataPath(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataPath_DataStoreId_Name_Current
    ON data.DataPath(DataStoreConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataPath_Id_Current
    ON data.DataPath(Id)
    WHERE IsCurrent = 1;
GO
