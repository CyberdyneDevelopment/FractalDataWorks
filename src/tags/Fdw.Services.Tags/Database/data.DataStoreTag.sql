-- A DataStore carries a Tag (FDW-3669): one row per DataStore and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a DataStore retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- DataStoreId holds NO foreign key: data.DataStore's Id is unique only among current rows (UX_DataStore_Id_Current), because the domain record has list
-- fields and is re-versioned on a change, so a foreign key cannot target it. The tag service checks the DataStore exists when it links,
-- and every read starts from the DataStore, so a link to a retired one is never shown.
CREATE TABLE data.DataStoreTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataStoreId        UNIQUEIDENTIFIER   NOT NULL
        ,TagId               UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_DataStoreTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_DataStoreTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
    );
GO

CREATE UNIQUE INDEX UX_DataStoreTag_Id_Current
    ON data.DataStoreTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataStoreTag_IsCurrent
    ON data.DataStoreTag(IsCurrent);
GO

CREATE INDEX IX_DataStoreTag_IsDeleted
    ON data.DataStoreTag(IsDeleted);
GO

CREATE INDEX IX_DataStoreTag_TagId
    ON data.DataStoreTag(TagId);
GO

CREATE INDEX IX_DataStoreTag_TenantId
    ON data.DataStoreTag(TenantId);
GO

-- Why: a DataStore carries a tag at most once.
CREATE UNIQUE INDEX UX_DataStoreTag_DataStoreId_TagId_Current
    ON data.DataStoreTag(DataStoreId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataStoreTag_Id
    ON data.DataStoreTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a DataStore carries: one row per DataStore and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataStoreTag';
GO
