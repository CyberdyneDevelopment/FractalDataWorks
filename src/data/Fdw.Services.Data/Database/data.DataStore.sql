-- The DataStore domain: Id, Name, Domain and Implementation, plus the fields a list of data stores shows
-- (ConnectionId, ClassificationId, LastDiscoveredAt, CreatedAt), so a list reads this table
-- alone. They live here and only here: reading a data store stamps them onto its implementation, and
-- saving one whose values differ writes a new version of this row from them (FDW-978, FDW-1003).
-- Everything else a DataStore is lives on data.DataStoreConfiguration, reached through this row.
-- CreatedAt is the data store's creation time, carried across versions; the audit CreateDate below is
-- the version's. ShowInLineage says whether lineage maps draw the store. A data store's description is a row of catalog.Description under the description type DataStore
-- (FDW-6208), not a column here: it is in the language of the caller's tenant, and the provider fills each page.
CREATE TABLE data.DataStore
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,ConnectionId        UNIQUEIDENTIFIER   NULL
        ,LastDiscoveredAt    DATETIMEOFFSET     NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId    INT                NOT NULL DEFAULT (470168002)
        ,CreatedAt           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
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
        -- 0 keeps the store off lineage maps (a log sink, a staging pass-through, a scratch store); its rows, pipelines and access are unchanged. Why last: a publish adds a last column without rebuilding the table.
        ,ShowInLineage       BIT                NOT NULL DEFAULT (1)
        -- ConnectionId cites the Connection domain row's Id with no foreign key (FDW-8397): the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current). The create and update routes resolve the connection by name and refuse a name that resolves to none.
        -- ConnectionId is NULL only for an abstract data store (store type Abstract, FDW-8723): one planned with paths, containers and fields and no connection. The data store validator requires it for every other store type and refuses it for Abstract; connecting the store sets it, under the same Id.
        ,CONSTRAINT PK_DataStore PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataStore_Id
    ON data.DataStore(Id);
GO

CREATE INDEX IX_DataStore_IsCurrent
    ON data.DataStore(IsCurrent);
GO

CREATE INDEX IX_DataStore_IsDeleted
    ON data.DataStore(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataStore_Name_Tenant_Current
    ON data.DataStore([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataStore_Name_Global_Current
    ON data.DataStore([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataStore_Id_Current
    ON data.DataStore(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataStore_ConnectionId
    ON data.DataStore(ConnectionId);
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DataStore domain -- names the implementation that holds each DataStore.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataStore';
GO
