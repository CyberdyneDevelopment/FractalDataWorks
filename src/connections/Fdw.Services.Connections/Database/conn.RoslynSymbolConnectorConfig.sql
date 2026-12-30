CREATE TABLE conn.RoslynSymbolConnectorConfig
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,ConnectorRowId       INT   NOT NULL
        -- Why: denormalized for fast lookup without joining back to Connection.
        ,ConnectionName       VARCHAR(200)      NOT NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_RoslynSymbolConnectorConfig_Connector FOREIGN KEY (ConnectorRowId) REFERENCES conn.Connector(RowId)
        ,CONSTRAINT PK_RoslynSymbolConnectorConfig PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_RoslynSymbolConnectorConfig_Id
    ON conn.RoslynSymbolConnectorConfig(Id);
GO

CREATE INDEX IX_RoslynSymbolConnectorConfig_IsCurrent
    ON conn.RoslynSymbolConnectorConfig(IsCurrent);
GO

CREATE INDEX IX_RoslynSymbolConnectorConfig_IsDeleted
    ON conn.RoslynSymbolConnectorConfig(IsDeleted);
GO

CREATE UNIQUE INDEX UX_RoslynSymbolConnectorConfig_ConnectorRowId_Current
    ON conn.RoslynSymbolConnectorConfig(ConnectorRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RoslynSymbolConnectorConfig_TenantId
    ON conn.RoslynSymbolConnectorConfig(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectorRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RoslynSymbolConnectorConfig_ConnectorRowId
    ON conn.RoslynSymbolConnectorConfig(ConnectorRowId);
GO
