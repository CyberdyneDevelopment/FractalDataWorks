CREATE TABLE transform.FieldTransformationConfigurationParameter
    (
         RowId                                  INT IDENTITY(1,1) NOT NULL
        -- Why these names: the configuration cascade names a child's keys after its owner's
        -- implementation configuration class minus "Configuration" -- FieldTransformationConfiguration
        -- -> FieldTransformationRowId (logical: the owning Transformation's Id) + FieldTransformationRowId.
        ,FieldTransformationRowId               INT                NOT NULL
        ,[Name]                                 VARCHAR(200)       NOT NULL
        ,[Value]                                VARCHAR(500)       NOT NULL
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
        ,CONSTRAINT PK_FieldTransformationConfigurationParameter PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_FieldTransformationConfigurationParameter_FieldTransformationConfiguration FOREIGN KEY (FieldTransformationRowId) REFERENCES transform.FieldTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_FieldTransformationConfigurationParameter_FieldTransformationRowId
    ON transform.FieldTransformationConfigurationParameter(FieldTransformationRowId);
GO

CREATE INDEX IX_FieldTransformationConfigurationParameter_TenantId
    ON transform.FieldTransformationConfigurationParameter(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One parameter value of a field transformation, named by the parameter its TransformationTypes option declares (ExpectedParameters).',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'FieldTransformationConfigurationParameter';
GO
