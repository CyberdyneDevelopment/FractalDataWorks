-- A data set's own value of one federation strategy option (FDW-6901): ReadsInParallel, MaxParallelReads or OrdersSources. It wins over the FDW-level
-- setting and the value the strategy declares. A child of the Federated or the Graph data set's own row, one owner column per kind as data.DataSetJoin
-- is, so it is re-versioned and retired with its data set and moves with it when a Federated data set is converted to Graph. No default: an option
-- the data set does not state has no row.
CREATE TABLE data.DataSetFederationOption
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        ,GraphDataSetConfigurationRowId      INT  NULL
        ,[Name]             VARCHAR(100)       NOT NULL
        ,OptionName         VARCHAR(100)       NOT NULL
        ,OptionValue        VARCHAR(100)       NOT NULL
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
        ,CONSTRAINT FK_DataSetFederationOption_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetFederationOption_GraphDataSetConfiguration FOREIGN KEY (GraphDataSetConfigurationRowId) REFERENCES data.GraphDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetFederationOption_Owner CHECK ((CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN GraphDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT CK_DataSetFederationOption_OptionName CHECK (OptionName IN ('ReadsInParallel', 'MaxParallelReads', 'OrdersSources'))
        ,CONSTRAINT PK_DataSetFederationOption PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by FederatedDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetFederationOption_FederatedDataSetConfigurationRowId
    ON data.DataSetFederationOption(FederatedDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by GraphDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetFederationOption_GraphDataSetConfigurationRowId
    ON data.DataSetFederationOption(GraphDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetFederationOption_Id
    ON data.DataSetFederationOption(Id);
GO

CREATE INDEX IX_DataSetFederationOption_IsCurrent
    ON data.DataSetFederationOption(IsCurrent);
GO

CREATE INDEX IX_DataSetFederationOption_IsDeleted
    ON data.DataSetFederationOption(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetFederationOption_Federated_OptionName_Current
    ON data.DataSetFederationOption(FederatedDataSetConfigurationRowId, OptionName)
    WHERE IsCurrent = 1 AND FederatedDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataSetFederationOption_Graph_OptionName_Current
    ON data.DataSetFederationOption(GraphDataSetConfigurationRowId, OptionName)
    WHERE IsCurrent = 1 AND GraphDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataSetFederationOption_Id_Current
    ON data.DataSetFederationOption(Id)
    WHERE IsCurrent = 1;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A data set''s own value of one federation strategy option (FDW-6901).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'DataSetFederationOption';
GO
