CREATE TABLE transform.BuiltTransformationConfigurationTableOutputGroupColumn
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- BuiltTransformationConfiguration -> BuiltTransformationRowId.
        ,BuiltTransformationRowId  INT                NOT NULL
        ,OutputName                VARCHAR(256)       NOT NULL
        ,ColumnName                VARCHAR(256)       NOT NULL
        ,Ordinal                   INT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT PK_BuiltTransformationConfigurationTableOutputGroupColumn PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_BuiltTransformationConfigurationTableOutputGroupColumn_BuiltTransformationConfiguration FOREIGN KEY (BuiltTransformationRowId) REFERENCES transform.BuiltTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutputGroupColumn_BuiltTransformationRowId
    ON transform.BuiltTransformationConfigurationTableOutputGroupColumn(BuiltTransformationRowId);
GO

CREATE UNIQUE INDEX UX_BuiltTransformationConfigurationTableOutputGroupColumn_OutputName_ColumnName_Current
    ON transform.BuiltTransformationConfigurationTableOutputGroupColumn(BuiltTransformationRowId, OutputName, ColumnName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutputGroupColumn_TenantId
    ON transform.BuiltTransformationConfigurationTableOutputGroupColumn(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One column whose values define a group, for a table output made of one row per group.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'BuiltTransformationConfigurationTableOutputGroupColumn';
GO
