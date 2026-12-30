CREATE TABLE transform.AggregateTransformationConfigurationAggregation
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- AggregateTransformationConfiguration -> AggregateTransformationRowId.
        ,AggregateTransformationRowId INT                NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,SourceField              VARCHAR(256)       NOT NULL
        ,AggregateFunction        VARCHAR(100)       NOT NULL
        ,OutputField              VARCHAR(256)       NOT NULL
        ,ExecutionOrder           INT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT PK_AggregateTransformationConfigurationAggregation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_AggregateTransformationConfigurationAggregation_AggregateTransformationConfiguration FOREIGN KEY (AggregateTransformationRowId) REFERENCES transform.AggregateTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_AggregateTransformationConfigurationAggregation_AggregateTransformationRowId
    ON transform.AggregateTransformationConfigurationAggregation(AggregateTransformationRowId);
GO

CREATE INDEX IX_AggregateTransformationConfigurationAggregation_TenantId
    ON transform.AggregateTransformationConfigurationAggregation(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One aggregate of an Aggregate transformation: AggregateFunction (an AggregationFunctions option) over SourceField, written to OutputField.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'AggregateTransformationConfigurationAggregation';
GO
