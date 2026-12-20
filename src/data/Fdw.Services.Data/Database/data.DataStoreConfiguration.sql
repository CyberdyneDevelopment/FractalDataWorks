-- The DataStore implementation: everything a DataStore carries beyond the fields its list shows, which
-- live on data.DataStore (ConnectionId, ClassificationId, LastDiscoveredAt, CreatedAt); its description is a row of
-- catalog.Description (FDW-6208).
-- Reached only through its domain row -- DataStoreRowId is the foreign key to the domain row; the
-- implementation carries no Id of its own.
CREATE TABLE data.DataStoreConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DataStoreRowId    INT                NOT NULL
        ,WriteMode         VARCHAR(100)      NULL
        ,IsActive          BIT                NOT NULL DEFAULT 1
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
        ,CONSTRAINT FK_DataStoreConfiguration_DataStore FOREIGN KEY (DataStoreRowId) REFERENCES data.DataStore(RowId)
        ,CONSTRAINT PK_DataStoreConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataStoreConfiguration_IsCurrent
    ON data.DataStoreConfiguration(IsCurrent);
GO

CREATE INDEX IX_DataStoreConfiguration_IsDeleted
    ON data.DataStoreConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataStoreConfiguration_DataStoreRowId_Current
    ON data.DataStoreConfiguration(DataStoreRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataStoreRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataStoreConfiguration_DataStoreRowId
    ON data.DataStoreConfiguration(DataStoreRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DataStore configuration.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataStoreConfiguration';
GO
