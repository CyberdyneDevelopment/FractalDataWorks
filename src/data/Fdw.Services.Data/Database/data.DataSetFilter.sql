-- FDW-4997: a data set's own filter conditions, applied with every read of it. A version-on-write child of exactly one Simple,
-- Compound or Federated data set implementation row (a Variation keeps its own StoredFilters). Conditions are ANDed in Ordinal order.
-- FieldName names a stored field of the data set, Operator a FilterOperators name, DataType a DataTypes name; Value is null only for an
-- operator that takes none (IsNull, IsNotNull). The rules are checked when the data set is saved and again when it is read.
CREATE TABLE data.DataSetFilter
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,SimpleDataSetConfigurationRowId  INT  NULL
        ,CompoundDataSetConfigurationRowId  INT  NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        ,FieldName          VARCHAR(200)       NOT NULL
        ,Operator           VARCHAR(50)        NOT NULL
        ,Value              NVARCHAR(4000)     NULL
        ,DataType           VARCHAR(50)        NOT NULL
        ,Ordinal            INT                NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetFilter_SimpleDataSetConfiguration FOREIGN KEY (SimpleDataSetConfigurationRowId) REFERENCES data.SimpleDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetFilter_CompoundDataSetConfiguration FOREIGN KEY (CompoundDataSetConfigurationRowId) REFERENCES data.CompoundDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetFilter_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetFilter_Owner CHECK ((CASE WHEN SimpleDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN CompoundDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT PK_DataSetFilter PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetFilter_Id
    ON data.DataSetFilter(Id);
GO

CREATE INDEX IX_DataSetFilter_SimpleDataSetConfigurationRowId
    ON data.DataSetFilter(SimpleDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetFilter_CompoundDataSetConfigurationRowId
    ON data.DataSetFilter(CompoundDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetFilter_FederatedDataSetConfigurationRowId
    ON data.DataSetFilter(FederatedDataSetConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_DataSetFilter_Id_Current
    ON data.DataSetFilter(Id)
    WHERE IsCurrent = 1;
GO
