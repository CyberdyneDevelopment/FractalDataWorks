CREATE TABLE conn.HttpConnectionHeader
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,HttpConnectionConfigurationRowId   INT   NOT NULL
        ,Name                  VARCHAR(200)      NOT NULL
        ,Value                 VARCHAR(1000)     NULL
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
        ,CONSTRAINT FK_HttpConnectionHeader_HttpConnectionConfiguration FOREIGN KEY (HttpConnectionConfigurationRowId) REFERENCES conn.HttpConnectionConfiguration(RowId)
        ,CONSTRAINT PK_HttpConnectionHeader PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by HttpConnectionConfigurationRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectionHeader_HttpConnectionConfigurationRowId
    ON conn.HttpConnectionHeader(HttpConnectionConfigurationRowId);
GO

CREATE INDEX IX_HttpConnectionHeader_Name
    ON conn.HttpConnectionHeader([Name]);
GO

CREATE INDEX IX_HttpConnectionHeader_IsCurrent
    ON conn.HttpConnectionHeader(IsCurrent);
GO

CREATE INDEX IX_HttpConnectionHeader_IsDeleted
    ON conn.HttpConnectionHeader(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HttpConnectionHeader_HttpConnectionConfigurationRowId_Name_Current
    ON conn.HttpConnectionHeader(HttpConnectionConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_HttpConnectionHeader_TenantId
    ON conn.HttpConnectionHeader(TenantId);
GO
