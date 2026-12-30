-- A DataSet carries a Tag (FDW-3669): one row per DataSet and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a DataSet retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- DataSetId cites the DataSet domain row's Id with no foreign key: the row is versioned on write, so its Id repeats across versions (UX_DataSet_Id_Current).
-- The API checks the data set exists before it is tagged.
CREATE TABLE data.DataSetTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataSetId          UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_DataSetTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_DataSetTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
    );
GO

CREATE UNIQUE INDEX UX_DataSetTag_Id_Current
    ON data.DataSetTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetTag_IsCurrent
    ON data.DataSetTag(IsCurrent);
GO

CREATE INDEX IX_DataSetTag_IsDeleted
    ON data.DataSetTag(IsDeleted);
GO

CREATE INDEX IX_DataSetTag_TagId
    ON data.DataSetTag(TagId);
GO

CREATE INDEX IX_DataSetTag_TenantId
    ON data.DataSetTag(TenantId);
GO

-- Why: a DataSet carries a tag at most once.
CREATE UNIQUE INDEX UX_DataSetTag_DataSetId_TagId_Current
    ON data.DataSetTag(DataSetId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetTag_Id
    ON data.DataSetTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a DataSet carries: one row per DataSet and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataSetTag';
GO
