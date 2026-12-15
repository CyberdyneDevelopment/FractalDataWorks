CREATE TABLE transform.LookupTransformationConfigurationLookup
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- LookupTransformationConfiguration -> LookupTransformationRowId.
        ,LookupTransformationRowId INT                NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,SourceKeyField           VARCHAR(256)       NOT NULL
        ,LookupKeyField           VARCHAR(256)       NOT NULL
        ,LookupValueField         VARCHAR(256)       NOT NULL
        ,OutputFieldPrefix        VARCHAR(100)       NULL
        ,JoinType                 VARCHAR(50)        NOT NULL DEFAULT 'Left'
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
        ,CONSTRAINT PK_LookupTransformationConfigurationLookup PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_LookupTransformationConfigurationLookup_LookupTransformationConfiguration FOREIGN KEY (LookupTransformationRowId) REFERENCES transform.LookupTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_LookupTransformationConfigurationLookup_LookupTransformationRowId
    ON transform.LookupTransformationConfigurationLookup(LookupTransformationRowId);
GO

CREATE INDEX IX_LookupTransformationConfigurationLookup_TenantId
    ON transform.LookupTransformationConfigurationLookup(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One join of a Lookup transformation: input SourceKeyField matched to the lookup input''s LookupKeyField, bringing LookupValueField across.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'LookupTransformationConfigurationLookup';
GO
