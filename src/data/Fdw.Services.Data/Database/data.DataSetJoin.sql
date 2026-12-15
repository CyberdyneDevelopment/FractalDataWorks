CREATE TABLE data.DataSetJoin
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,CompoundDataSetConfigurationRowId  INT  NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        ,LeftSourceName     VARCHAR(200)       NOT NULL
        ,RightSourceName    VARCHAR(200)       NOT NULL
        ,JoinType           VARCHAR(20)        NOT NULL
        ,Ordinal            INT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT FK_DataSetJoin_CompoundDataSetConfiguration FOREIGN KEY (CompoundDataSetConfigurationRowId) REFERENCES data.CompoundDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetJoin_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetJoin_Owner CHECK ((CASE WHEN CompoundDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT PK_DataSetJoin PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by CompoundDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetJoin_CompoundDataSetConfigurationRowId
    ON data.DataSetJoin(CompoundDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by FederatedDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetJoin_FederatedDataSetConfigurationRowId
    ON data.DataSetJoin(FederatedDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetJoin_Id
    ON data.DataSetJoin(Id);
GO

CREATE INDEX IX_DataSetJoin_IsCurrent
    ON data.DataSetJoin(IsCurrent);
GO

CREATE INDEX IX_DataSetJoin_IsDeleted
    ON data.DataSetJoin(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetJoin_DataSetConfigurationRowId_Ordinal_Current_Compound
    ON data.DataSetJoin(CompoundDataSetConfigurationRowId, Ordinal)
    WHERE IsCurrent = 1 AND CompoundDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO
CREATE UNIQUE INDEX UX_DataSetJoin_DataSetConfigurationRowId_Ordinal_Current_Federated
    ON data.DataSetJoin(FederatedDataSetConfigurationRowId, Ordinal)
    WHERE IsCurrent = 1 AND FederatedDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataSetJoin_Id_Current
    ON data.DataSetJoin(Id)
    WHERE IsCurrent = 1;
GO
