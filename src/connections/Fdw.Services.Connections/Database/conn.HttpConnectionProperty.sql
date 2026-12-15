CREATE TABLE conn.HttpConnectionProperty
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,HttpConnectionConfigurationRowId   INT   NOT NULL
        ,Name                  VARCHAR(400)      NOT NULL
        ,Value                 VARCHAR(4000)     NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_HttpConnectionProperty PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_HttpConnectionProperty_HttpConnectionConfiguration FOREIGN KEY (HttpConnectionConfigurationRowId) REFERENCES conn.HttpConnectionConfiguration(RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by HttpConnectionConfigurationRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectionProperty_HttpConnectionConfigurationRowId
    ON conn.HttpConnectionProperty(HttpConnectionConfigurationRowId);
GO

CREATE INDEX IX_HttpConnectionProperty_Name
    ON conn.HttpConnectionProperty(Name);
GO

CREATE INDEX IX_HttpConnectionProperty_IsCurrent
    ON conn.HttpConnectionProperty(IsCurrent);
GO

CREATE INDEX IX_HttpConnectionProperty_IsDeleted
    ON conn.HttpConnectionProperty(IsDeleted);
GO

CREATE INDEX IX_HttpConnectionProperty_TenantId
    ON conn.HttpConnectionProperty(TenantId);
GO

CREATE UNIQUE INDEX UX_HttpConnectionProperty_HttpConnectionConfigurationRowId_Name_Current
    ON conn.HttpConnectionProperty(HttpConnectionConfigurationRowId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
