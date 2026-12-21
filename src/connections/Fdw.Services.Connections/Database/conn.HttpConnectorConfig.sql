CREATE TABLE conn.HttpConnectorConfig
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,ConnectorRowId       INT   NOT NULL
        -- Why: denormalized for fast lookup without joining back to Connection.
        ,ConnectionName       VARCHAR(200)      NOT NULL
        ,UrlTemplate          VARCHAR(2000)     NOT NULL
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
        ,CONSTRAINT FK_HttpConnectorConfig_Connector FOREIGN KEY (ConnectorRowId) REFERENCES conn.Connector(RowId)
        ,CONSTRAINT PK_HttpConnectorConfig PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HttpConnectorConfig_IsCurrent
    ON conn.HttpConnectorConfig(IsCurrent);
GO

CREATE INDEX IX_HttpConnectorConfig_IsDeleted
    ON conn.HttpConnectorConfig(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HttpConnectorConfig_ConnectorRowId_Current
    ON conn.HttpConnectorConfig(ConnectorRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HttpConnectorConfig_TenantId
    ON conn.HttpConnectorConfig(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectorRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectorConfig_ConnectorRowId
    ON conn.HttpConnectorConfig(ConnectorRowId);
GO
