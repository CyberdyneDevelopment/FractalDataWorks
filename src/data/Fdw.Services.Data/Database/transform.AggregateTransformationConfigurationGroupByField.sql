CREATE TABLE transform.AggregateTransformationConfigurationGroupByField
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- AggregateTransformationConfiguration -> AggregateTransformationRowId.
        ,AggregateTransformationRowId INT                NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,FieldName                VARCHAR(256)       NOT NULL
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
        ,CONSTRAINT PK_AggregateTransformationConfigurationGroupByField PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_AggregateTransformationConfigurationGroupByField_AggregateTransformationConfiguration FOREIGN KEY (AggregateTransformationRowId) REFERENCES transform.AggregateTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_AggregateTransformationConfigurationGroupByField_AggregateTransformationRowId
    ON transform.AggregateTransformationConfigurationGroupByField(AggregateTransformationRowId);
GO

CREATE INDEX IX_AggregateTransformationConfigurationGroupByField_TenantId
    ON transform.AggregateTransformationConfigurationGroupByField(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One group-by field of an Aggregate transformation, in Ordinal order.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'AggregateTransformationConfigurationGroupByField';
GO
