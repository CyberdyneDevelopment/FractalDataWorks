CREATE TABLE transform.BuiltTransformationConfigurationDerived
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- BuiltTransformationConfiguration -> BuiltTransformationRowId.
        ,BuiltTransformationRowId  INT                NOT NULL
        ,[Name]                    VARCHAR(256)       NOT NULL
        ,Kind                      VARCHAR(20)        NOT NULL
        ,TableName                 VARCHAR(256)       NOT NULL
        ,ColumnName                VARCHAR(256)       NOT NULL
        ,KeyColumn                 VARCHAR(256)       NULL
        ,MatchField                VARCHAR(256)       NULL
        ,ExecutionOrder            INT                NOT NULL DEFAULT 0
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_BuiltTransformationConfigurationDerived PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_BuiltTransformationConfigurationDerived_BuiltTransformationConfiguration FOREIGN KEY (BuiltTransformationRowId) REFERENCES transform.BuiltTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_BuiltTransformationConfigurationDerived_BuiltTransformationRowId
    ON transform.BuiltTransformationConfigurationDerived(BuiltTransformationRowId);
GO

CREATE UNIQUE INDEX UX_BuiltTransformationConfigurationDerived_Name_Current
    ON transform.BuiltTransformationConfigurationDerived(BuiltTransformationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_BuiltTransformationConfigurationDerived_TenantId
    ON transform.BuiltTransformationConfigurationDerived(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A total (Sum, Count, Min, Max, Average over a column of a table) or a Lookup of a value in another table, that formulas of a Built transformation read by name.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'BuiltTransformationConfigurationDerived';
GO
