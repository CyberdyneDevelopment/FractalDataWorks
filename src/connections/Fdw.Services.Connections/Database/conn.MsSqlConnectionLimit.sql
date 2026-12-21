CREATE TABLE conn.MsSqlConnectionLimit
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,MsSqlConnectionLimitId     UNIQUEIDENTIFIER   NOT NULL DEFAULT (newid())
        ,MsSqlConnectionConfigurationRowId       INT   NOT NULL
        ,LimitType                  VARCHAR(100)       NOT NULL
        ,TenantId                   UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId             UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_MsSqlConnectionLimit_MsSqlConnectionConfiguration FOREIGN KEY (MsSqlConnectionConfigurationRowId) REFERENCES conn.MsSqlConnectionConfiguration(RowId)
        ,CONSTRAINT PK_MsSqlConnectionLimit PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_MsSqlConnectionLimit_MsSqlConnectionConfigurationRowId
    ON conn.MsSqlConnectionLimit(MsSqlConnectionConfigurationRowId);
GO

CREATE INDEX IX_MsSqlConnectionLimit_LimitType
    ON conn.MsSqlConnectionLimit(LimitType);
GO

CREATE INDEX IX_MsSqlConnectionLimit_IsCurrent
    ON conn.MsSqlConnectionLimit(IsCurrent);
GO

CREATE INDEX IX_MsSqlConnectionLimit_IsDeleted
    ON conn.MsSqlConnectionLimit(IsDeleted);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by MsSqlConnectionLimitId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_MsSqlConnectionLimit_MsSqlConnectionLimitId
    ON conn.MsSqlConnectionLimit(MsSqlConnectionLimitId);
GO
