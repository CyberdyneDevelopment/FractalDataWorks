CREATE TABLE transform.CalculateTransformationConfigurationCalculation
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- CalculateTransformationConfiguration -> CalculateTransformationRowId.
        ,CalculateTransformationRowId INT                NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,OutputField              VARCHAR(256)       NOT NULL
        ,Expression               VARCHAR(2000)      NOT NULL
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
        ,CONSTRAINT PK_CalculateTransformationConfigurationCalculation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_CalculateTransformationConfigurationCalculation_CalculateTransformationConfiguration FOREIGN KEY (CalculateTransformationRowId) REFERENCES transform.CalculateTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_CalculateTransformationConfigurationCalculation_CalculateTransformationRowId
    ON transform.CalculateTransformationConfigurationCalculation(CalculateTransformationRowId);
GO

CREATE INDEX IX_CalculateTransformationConfigurationCalculation_TenantId
    ON transform.CalculateTransformationConfigurationCalculation(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One computed column of a Calculate transformation: Expression over the input record, written to OutputField, in ExecutionOrder.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'CalculateTransformationConfigurationCalculation';
GO
