CREATE TABLE data.DataSetAggregate
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER   NOT NULL
        ,SimpleDataSetConfigurationRowId  INT  NOT NULL
        ,AggregateColumnName    VARCHAR(200)      NOT NULL
        ,GroupByFieldNames      VARCHAR(1000)     NOT NULL
        ,AggregateFunctionName  VARCHAR(50)       NOT NULL
        ,InputFieldName         VARCHAR(200)      NOT NULL
        ,DisplayName            VARCHAR(200)      NULL
        ,Ordinal                INT                NOT NULL
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetAggregate_SimpleDataSetConfiguration FOREIGN KEY (SimpleDataSetConfigurationRowId) REFERENCES data.SimpleDataSetConfiguration(RowId)
        ,CONSTRAINT PK_DataSetAggregate PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_DataSetAggregate_Id_Current
    ON data.DataSetAggregate(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_DataSetAggregate_DataSetId_Ordinal_Current
    ON data.DataSetAggregate(SimpleDataSetConfigurationRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

GO

CREATE INDEX IX_DataSetAggregate_DataSetRowId
    ON data.DataSetAggregate(SimpleDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetAggregate_IsCurrent
    ON data.DataSetAggregate(IsCurrent);
GO

CREATE INDEX IX_DataSetAggregate_IsDeleted
    ON data.DataSetAggregate(IsDeleted);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetAggregate_Id
    ON data.DataSetAggregate(Id);
GO
