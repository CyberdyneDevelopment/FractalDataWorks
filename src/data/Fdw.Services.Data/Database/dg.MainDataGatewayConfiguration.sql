CREATE TABLE dg.MainDataGatewayConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DataGatewayId       UNIQUEIDENTIFIER  NOT NULL
        ,DataGatewayRowId    INT               NOT NULL
        ,IsEnabled           BIT               NOT NULL DEFAULT 1
        ,EnableCache         BIT               NOT NULL DEFAULT 0
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-8718: last in the table, as a column added to a shipped table is, so the publish adds it without rebuilding the table.
        ,PrivilegedReadPermission VARCHAR(256) NULL
        ,CONSTRAINT FK_MainDataGatewayConfiguration_DataGateway FOREIGN KEY (DataGatewayRowId) REFERENCES dg.DataGateway(RowId)
        ,CONSTRAINT PK_MainDataGatewayConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by DataGatewayRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_MainDataGatewayConfiguration_DataGatewayRowId
    ON dg.MainDataGatewayConfiguration(DataGatewayRowId);
GO

CREATE INDEX IX_MainDataGatewayConfiguration_DataGatewayId
    ON dg.MainDataGatewayConfiguration(DataGatewayId);
GO
CREATE INDEX IX_MainDataGatewayConfiguration_IsCurrent ON dg.MainDataGatewayConfiguration(IsCurrent);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The main implementation of the data-gateway domain.',
    @level0type = N'SCHEMA', @level0name = N'dg',
    @level1type = N'TABLE',  @level1name = N'MainDataGatewayConfiguration';
GO
