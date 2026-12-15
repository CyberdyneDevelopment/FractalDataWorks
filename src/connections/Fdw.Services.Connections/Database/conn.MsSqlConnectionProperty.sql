CREATE TABLE conn.MsSqlConnectionProperty
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,MsSqlConnectionConfigurationRowId   INT   NOT NULL
        ,Name                   VARCHAR(400)      NOT NULL
        ,Value                  VARCHAR(4000)     NULL
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(256)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_MsSqlConnectionProperty PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_MsSqlConnectionProperty_MsSqlConnectionConfiguration FOREIGN KEY (MsSqlConnectionConfigurationRowId) REFERENCES conn.MsSqlConnectionConfiguration(RowId)
    );
GO

CREATE INDEX IX_MsSqlConnectionProperty_MsSqlConnectionConfigurationRowId
    ON conn.MsSqlConnectionProperty(MsSqlConnectionConfigurationRowId);
GO

CREATE INDEX IX_MsSqlConnectionProperty_Name
    ON conn.MsSqlConnectionProperty(Name);
GO

CREATE INDEX IX_MsSqlConnectionProperty_IsCurrent
    ON conn.MsSqlConnectionProperty(IsCurrent);
GO

CREATE INDEX IX_MsSqlConnectionProperty_IsDeleted
    ON conn.MsSqlConnectionProperty(IsDeleted);
GO

CREATE INDEX IX_MsSqlConnectionProperty_TenantId
    ON conn.MsSqlConnectionProperty(TenantId);
GO

CREATE UNIQUE INDEX UX_MsSqlConnectionProperty_MsSqlConnectionConfigurationId_Name_Current
    ON conn.MsSqlConnectionProperty(MsSqlConnectionConfigurationRowId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
