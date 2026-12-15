CREATE TABLE transform.BuiltTransformationConfigurationTableOutput
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- BuiltTransformationConfiguration -> BuiltTransformationRowId.
        ,BuiltTransformationRowId  INT                NOT NULL
        ,[Name]                    VARCHAR(256)       NOT NULL
        ,RowSource                 VARCHAR(20)        NOT NULL
        ,SourceTable               VARCHAR(256)       NULL
        ,IndexColumn               VARCHAR(256)       NULL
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
        ,CONSTRAINT PK_BuiltTransformationConfigurationTableOutput PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_BuiltTransformationConfigurationTableOutput_BuiltTransformationConfiguration FOREIGN KEY (BuiltTransformationRowId) REFERENCES transform.BuiltTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutput_BuiltTransformationRowId
    ON transform.BuiltTransformationConfigurationTableOutput(BuiltTransformationRowId);
GO

CREATE UNIQUE INDEX UX_BuiltTransformationConfigurationTableOutput_Name_Current
    ON transform.BuiltTransformationConfigurationTableOutput(BuiltTransformationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutput_TenantId
    ON transform.BuiltTransformationConfigurationTableOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One table a Built transformation writes. RowSource says how its rows are decided: Each (one per row of SourceTable), Count (a number worked out by a formula, positions in IndexColumn) or EachGroup (one per group of SourceTable).',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'BuiltTransformationConfigurationTableOutput';
GO
