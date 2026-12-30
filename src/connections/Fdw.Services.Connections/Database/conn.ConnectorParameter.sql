CREATE TABLE conn.ConnectorParameter
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,ConnectorId          UNIQUEIDENTIFIER   NOT NULL
        ,ConnectorRowId       INT   NOT NULL
        ,Name                 VARCHAR(200)      NOT NULL
        ,Value                VARCHAR(MAX)      NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ConnectorParameter_Connector FOREIGN KEY (ConnectorRowId) REFERENCES conn.Connector(RowId)
        ,CONSTRAINT PK_ConnectorParameter PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by ConnectorRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ConnectorParameter_ConnectorRowId
    ON conn.ConnectorParameter(ConnectorRowId);
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ConnectorParameter_Id
    ON conn.ConnectorParameter(Id);
GO

CREATE INDEX IX_ConnectorParameter_ConnectorId
    ON conn.ConnectorParameter(ConnectorId);
GO

CREATE INDEX IX_ConnectorParameter_Name
    ON conn.ConnectorParameter(Name);
GO

CREATE INDEX IX_ConnectorParameter_IsCurrent
    ON conn.ConnectorParameter(IsCurrent);
GO

CREATE INDEX IX_ConnectorParameter_IsDeleted
    ON conn.ConnectorParameter(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ConnectorParameter_ConnectorId_Name_Current
    ON conn.ConnectorParameter(ConnectorId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ConnectorParameter_TenantId
    ON conn.ConnectorParameter(TenantId);
GO
