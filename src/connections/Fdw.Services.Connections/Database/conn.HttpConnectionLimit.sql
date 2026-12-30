CREATE TABLE conn.HttpConnectionLimit
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,HttpConnectionLimitId      UNIQUEIDENTIFIER   NOT NULL DEFAULT (newid())
        ,HttpConnectionConfigurationRowId        INT   NOT NULL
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
        ,CONSTRAINT FK_HttpConnectionLimit_HttpConnectionConfiguration FOREIGN KEY (HttpConnectionConfigurationRowId) REFERENCES conn.HttpConnectionConfiguration(RowId)
        ,CONSTRAINT PK_HttpConnectionLimit PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by HttpConnectionConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HttpConnectionLimit_HttpConnectionConfigurationRowId
    ON conn.HttpConnectionLimit(HttpConnectionConfigurationRowId);
GO

CREATE INDEX IX_HttpConnectionLimit_LimitType
    ON conn.HttpConnectionLimit(LimitType);
GO

CREATE INDEX IX_HttpConnectionLimit_IsCurrent
    ON conn.HttpConnectionLimit(IsCurrent);
GO

CREATE INDEX IX_HttpConnectionLimit_IsDeleted
    ON conn.HttpConnectionLimit(IsDeleted);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by HttpConnectionLimitId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HttpConnectionLimit_HttpConnectionLimitId
    ON conn.HttpConnectionLimit(HttpConnectionLimitId);
GO
