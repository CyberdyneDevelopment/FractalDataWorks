CREATE TABLE conn.MsSqlConcurrency
    (
         RowId                          INT IDENTITY(1,1) NOT NULL
        ,MsSqlConnectionLimitId         UNIQUEIDENTIFIER   NOT NULL
        ,MsSqlConnectionLimitRowId      INT   NOT NULL
        ,MaxConcurrentQueries           INT                NOT NULL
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
        ,CONSTRAINT FK_MsSqlConcurrency_MsSqlConnectionLimit FOREIGN KEY (MsSqlConnectionLimitRowId) REFERENCES conn.MsSqlConnectionLimit(RowId)
        ,CONSTRAINT PK_MsSqlConcurrency PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by MsSqlConnectionLimitRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_MsSqlConcurrency_MsSqlConnectionLimitRowId
    ON conn.MsSqlConcurrency(MsSqlConnectionLimitRowId);
GO

CREATE INDEX IX_MsSqlConcurrency_MsSqlConnectionLimitId
    ON conn.MsSqlConcurrency(MsSqlConnectionLimitId);
GO

CREATE INDEX IX_MsSqlConcurrency_IsCurrent
    ON conn.MsSqlConcurrency(IsCurrent);
GO
