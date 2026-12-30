CREATE TABLE transform.MapTransformationConfigurationFieldMapping
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- MapTransformationConfiguration -> MapTransformationRowId.
        ,MapTransformationRowId   INT                NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,SourceField              VARCHAR(256)       NOT NULL
        ,DestinationField         VARCHAR(256)       NOT NULL
        ,DefaultValue             VARCHAR(500)       NULL
        ,TargetType               VARCHAR(100)       NULL
        ,IsRequired               BIT                NOT NULL DEFAULT 0
        -- No DEFAULT (FDW-3823): every insert states whether the mapping runs; the configuration cascade always writes it.
        ,IsEnabled                BIT                NOT NULL
        ,Ordinal                  INT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT PK_MapTransformationConfigurationFieldMapping PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_MapTransformationConfigurationFieldMapping_MapTransformationConfiguration FOREIGN KEY (MapTransformationRowId) REFERENCES transform.MapTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_MapTransformationConfigurationFieldMapping_MapTransformationRowId
    ON transform.MapTransformationConfigurationFieldMapping(MapTransformationRowId);
GO

CREATE INDEX IX_MapTransformationConfigurationFieldMapping_TenantId
    ON transform.MapTransformationConfigurationFieldMapping(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One field mapping of a Map transformation: SourceField of the input becomes DestinationField of the output, in Ordinal order.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'MapTransformationConfigurationFieldMapping';
GO
