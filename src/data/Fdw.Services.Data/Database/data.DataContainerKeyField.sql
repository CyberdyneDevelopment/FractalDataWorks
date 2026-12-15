CREATE TABLE data.DataContainerKeyField
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,DataContainerFieldId    UNIQUEIDENTIFIER   NOT NULL
        -- Why the fields are cited by Id: a field row is re-inserted with its owner's every save, so its
        -- RowId changes and its Id does not. The key itself holds this row: DataContainerKeyRowId.
        ,DataContainerKeyRowId   INT                NOT NULL
        ,KeyType                 VARCHAR(50)       NOT NULL
        ,Ordinal                 INT                NOT NULL
        ,ReferencedFieldId    UNIQUEIDENTIFIER   NULL
        ,TenantId                UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId       UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataContainerKeyField_DataContainerKey FOREIGN KEY (DataContainerKeyRowId) REFERENCES data.DataContainerKey(RowId)
        ,CONSTRAINT PK_DataContainerKeyField PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataContainerKeyField_Id
    ON data.DataContainerKeyField(Id);
GO

-- FDW-9487: the configuration providers read this table by DataContainerKeyRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataContainerKeyField_DataContainerKeyRowId
    ON data.DataContainerKeyField(DataContainerKeyRowId);
GO

CREATE UNIQUE INDEX UX_DataContainerKeyField_Field_Key_KeyType_Current
    ON data.DataContainerKeyField(DataContainerFieldId, DataContainerKeyRowId, KeyType)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DataContainerKeyField_IsCurrent
    ON data.DataContainerKeyField(IsCurrent);
GO

CREATE INDEX IX_DataContainerKeyField_IsDeleted
    ON data.DataContainerKeyField(IsDeleted);
GO

CREATE INDEX IX_DataContainerKeyField_ReferencedFieldId
    ON data.DataContainerKeyField(ReferencedFieldId)
    WHERE ReferencedFieldId IS NOT NULL AND IsCurrent = 1;
GO
