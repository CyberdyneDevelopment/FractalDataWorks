CREATE TABLE conn.HttpConnectionSoap
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,HttpConnectionConfigurationRowId   INT   NOT NULL
        ,DefaultNamespace      VARCHAR(500)      NULL
        ,SoapActionPattern     VARCHAR(500)      NULL
        ,Source                VARCHAR(200)      NULL
        ,UserId                VARCHAR(200)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_HttpConnectionSoap_HttpConnectionConfiguration FOREIGN KEY (HttpConnectionConfigurationRowId) REFERENCES conn.HttpConnectionConfiguration(RowId)
        ,CONSTRAINT PK_HttpConnectionSoap PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HttpConnectionSoap_IsCurrent
    ON conn.HttpConnectionSoap(IsCurrent);
GO

CREATE INDEX IX_HttpConnectionSoap_IsDeleted
    ON conn.HttpConnectionSoap(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HttpConnectionSoap_HttpConnectionConfigurationRowId_Current
    ON conn.HttpConnectionSoap(HttpConnectionConfigurationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HttpConnectionSoap_TenantId
    ON conn.HttpConnectionSoap(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by HttpConnectionConfigurationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectionSoap_HttpConnectionConfigurationRowId
    ON conn.HttpConnectionSoap(HttpConnectionConfigurationRowId);
GO
