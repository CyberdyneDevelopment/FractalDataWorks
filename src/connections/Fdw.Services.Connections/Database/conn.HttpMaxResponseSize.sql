CREATE TABLE conn.HttpMaxResponseSize
    (
         RowId                          INT IDENTITY(1,1) NOT NULL
        ,HttpConnectionLimitId          UNIQUEIDENTIFIER   NOT NULL
        ,HttpConnectionLimitRowId       INT   NOT NULL
        ,MaxMb                          DECIMAL(18, 2)     NOT NULL
        ,TenantId                       UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                 UNIQUEIDENTIFIER   NULL
        ,IsCurrent                      BIT                NOT NULL DEFAULT 1
        ,IsDeleted                      BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                  DATETIMEOFFSET     NULL
        ,CreateDate                     DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                     DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_HttpMaxResponseSize_HttpConnectionLimit FOREIGN KEY (HttpConnectionLimitRowId) REFERENCES conn.HttpConnectionLimit(RowId)
        ,CONSTRAINT PK_HttpMaxResponseSize PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by HttpConnectionLimitRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HttpMaxResponseSize_HttpConnectionLimitRowId
    ON conn.HttpMaxResponseSize(HttpConnectionLimitRowId);
GO

CREATE INDEX IX_HttpMaxResponseSize_HttpConnectionLimitId
    ON conn.HttpMaxResponseSize(HttpConnectionLimitId);
GO

CREATE INDEX IX_HttpMaxResponseSize_IsCurrent
    ON conn.HttpMaxResponseSize(IsCurrent);
GO
