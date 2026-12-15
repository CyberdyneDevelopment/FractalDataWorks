CREATE TABLE conn.MsSqlQueryTimeout
    (
         RowId                          INT IDENTITY(1,1) NOT NULL
        ,MsSqlConnectionLimitId         UNIQUEIDENTIFIER   NOT NULL
        ,MsSqlConnectionLimitRowId      INT   NOT NULL
        ,TimeoutSeconds                 INT                NOT NULL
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
        ,CONSTRAINT FK_MsSqlQueryTimeout_MsSqlConnectionLimit FOREIGN KEY (MsSqlConnectionLimitRowId) REFERENCES conn.MsSqlConnectionLimit(RowId)
        ,CONSTRAINT PK_MsSqlQueryTimeout PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by MsSqlConnectionLimitRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_MsSqlQueryTimeout_MsSqlConnectionLimitRowId
    ON conn.MsSqlQueryTimeout(MsSqlConnectionLimitRowId);
GO

CREATE INDEX IX_MsSqlQueryTimeout_MsSqlConnectionLimitId
    ON conn.MsSqlQueryTimeout(MsSqlConnectionLimitId);
GO

CREATE INDEX IX_MsSqlQueryTimeout_IsCurrent
    ON conn.MsSqlQueryTimeout(IsCurrent);
GO
