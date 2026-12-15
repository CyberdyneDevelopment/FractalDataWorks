CREATE TABLE data.DataSetKeyField
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,SimpleDataSetConfigurationRowId  INT  NULL
        ,CompoundDataSetConfigurationRowId  INT  NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        -- Why nullable: a key can name a field the dataset has not declared yet. Null says what is true:
        -- no field yet. Fields are cited by Id: a field row is re-inserted with the data set's every
        -- save, so its RowId changes and its Id does not.
        ,DataSetFieldId       UNIQUEIDENTIFIER   NULL
        ,KeyName                 VARCHAR(256)      NOT NULL
        ,KeyType                 VARCHAR(50)       NOT NULL
        ,Ordinal                 INT                NOT NULL
        ,ReferencedFieldId    UNIQUEIDENTIFIER   NULL
        ,TenantId                UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId          UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetKeyField_SimpleDataSetConfiguration FOREIGN KEY (SimpleDataSetConfigurationRowId) REFERENCES data.SimpleDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetKeyField_CompoundDataSetConfiguration FOREIGN KEY (CompoundDataSetConfigurationRowId) REFERENCES data.CompoundDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetKeyField_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetKeyField_Owner CHECK ((CASE WHEN SimpleDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN CompoundDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT PK_DataSetKeyField PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetKeyField_Id
    ON data.DataSetKeyField(Id);
GO

-- FDW-9487: the configuration providers read this table by SimpleDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetKeyField_SimpleDataSetConfigurationRowId
    ON data.DataSetKeyField(SimpleDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by CompoundDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetKeyField_CompoundDataSetConfigurationRowId
    ON data.DataSetKeyField(CompoundDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by FederatedDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetKeyField_FederatedDataSetConfigurationRowId
    ON data.DataSetKeyField(FederatedDataSetConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_DataSetKeyField_Field_KeyName_KeyType_Current
    ON data.DataSetKeyField(DataSetFieldId, KeyName, KeyType)
    -- Why the NOT NULL clause: SQL Server treats NULLs as EQUAL in a unique index, so once
    -- DataSetFieldId became nullable two key fields that both name an undeclared field and
    -- share a name and type collided here — error 2601 on (<NULL>, Id, Surrogate). The index
    -- exists to stop one field carrying the same key twice; it has nothing to say about rows
    -- that name no field at all.
    WHERE DataSetFieldId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DataSetKeyField_IsCurrent
    ON data.DataSetKeyField(IsCurrent);
GO

CREATE INDEX IX_DataSetKeyField_IsDeleted
    ON data.DataSetKeyField(IsDeleted);
GO

CREATE INDEX IX_DataSetKeyField_ReferencedFieldId
    ON data.DataSetKeyField(ReferencedFieldId)
    WHERE ReferencedFieldId IS NOT NULL AND IsCurrent = 1;
GO

CREATE INDEX IX_DataSetKeyField_DataSetId_Simple
    ON data.DataSetKeyField(SimpleDataSetConfigurationRowId)
    WHERE SimpleDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetKeyField_DataSetId_Compound
    ON data.DataSetKeyField(CompoundDataSetConfigurationRowId)
    WHERE CompoundDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetKeyField_DataSetId_Federated
    ON data.DataSetKeyField(FederatedDataSetConfigurationRowId)
    WHERE FederatedDataSetConfigurationRowId IS NOT NULL;
GO
