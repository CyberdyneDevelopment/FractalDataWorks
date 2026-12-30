CREATE TABLE conn.PostgreSqlConnectionProperty
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,PostgreSqlConnectionConfigurationRowId   INT   NOT NULL
        ,Name                        VARCHAR(400)      NOT NULL
        ,Value                       VARCHAR(4000)     NULL
        ,TenantId                    UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_PostgreSqlConnectionProperty PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_PostgreSqlConnectionProperty_PostgreSqlConnectionConfiguration FOREIGN KEY (PostgreSqlConnectionConfigurationRowId) REFERENCES conn.PostgreSqlConnectionConfiguration(RowId)
    );
GO

CREATE INDEX IX_PostgreSqlConnectionProperty_PostgreSqlConnectionConfigurationRowId
    ON conn.PostgreSqlConnectionProperty(PostgreSqlConnectionConfigurationRowId);
GO

CREATE INDEX IX_PostgreSqlConnectionProperty_Name
    ON conn.PostgreSqlConnectionProperty(Name);
GO

CREATE INDEX IX_PostgreSqlConnectionProperty_IsCurrent
    ON conn.PostgreSqlConnectionProperty(IsCurrent);
GO

CREATE INDEX IX_PostgreSqlConnectionProperty_IsDeleted
    ON conn.PostgreSqlConnectionProperty(IsDeleted);
GO

CREATE INDEX IX_PostgreSqlConnectionProperty_TenantId
    ON conn.PostgreSqlConnectionProperty(TenantId);
GO

CREATE UNIQUE INDEX UX_PostgreSqlConnectionProperty_PostgreSqlConnectionConfigurationId_Name_Current
    ON conn.PostgreSqlConnectionProperty(PostgreSqlConnectionConfigurationRowId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
