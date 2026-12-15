CREATE TABLE conn.SqliteConnectionProperty
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,SqliteConnectionConfigurationRowId   INT   NOT NULL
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
        ,CONSTRAINT PK_SqliteConnectionProperty PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_SqliteConnectionProperty_SqliteConnectionConfiguration FOREIGN KEY (SqliteConnectionConfigurationRowId) REFERENCES conn.SqliteConnectionConfiguration(RowId)
    );
GO

CREATE INDEX IX_SqliteConnectionProperty_SqliteConnectionConfigurationRowId
    ON conn.SqliteConnectionProperty(SqliteConnectionConfigurationRowId);
GO

CREATE INDEX IX_SqliteConnectionProperty_Name
    ON conn.SqliteConnectionProperty(Name);
GO

CREATE INDEX IX_SqliteConnectionProperty_IsCurrent
    ON conn.SqliteConnectionProperty(IsCurrent);
GO

CREATE INDEX IX_SqliteConnectionProperty_IsDeleted
    ON conn.SqliteConnectionProperty(IsDeleted);
GO

CREATE INDEX IX_SqliteConnectionProperty_TenantId
    ON conn.SqliteConnectionProperty(TenantId);
GO

CREATE UNIQUE INDEX UX_SqliteConnectionProperty_SqliteConnectionConfigurationId_Name_Current
    ON conn.SqliteConnectionProperty(SqliteConnectionConfigurationRowId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
