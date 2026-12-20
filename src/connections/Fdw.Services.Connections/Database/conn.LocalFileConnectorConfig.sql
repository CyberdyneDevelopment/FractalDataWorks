CREATE TABLE conn.LocalFileConnectorConfig
    (
         RowId                INT IDENTITY(1,1) NOT NULL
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
        ,CONSTRAINT FK_LocalFileConnectorConfig_Connector FOREIGN KEY (ConnectorRowId) REFERENCES conn.Connector(RowId)
        ,CONSTRAINT PK_LocalFileConnectorConfig PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_LocalFileConnectorConfig_IsCurrent
    ON conn.LocalFileConnectorConfig(IsCurrent);
GO

CREATE INDEX IX_LocalFileConnectorConfig_IsDeleted
    ON conn.LocalFileConnectorConfig(IsDeleted);
GO

CREATE UNIQUE INDEX UX_LocalFileConnectorConfig_ConnectorRowId_Current
    ON conn.LocalFileConnectorConfig(ConnectorRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_LocalFileConnectorConfig_TenantId
    ON conn.LocalFileConnectorConfig(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectorRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_LocalFileConnectorConfig_ConnectorRowId
    ON conn.LocalFileConnectorConfig(ConnectorRowId);
GO
