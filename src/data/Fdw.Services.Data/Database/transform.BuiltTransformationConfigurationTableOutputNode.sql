CREATE TABLE transform.BuiltTransformationConfigurationTableOutputNode
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        -- Why this name: the configuration cascade names a child's key after its owner's implementation
        -- configuration class minus "Configuration" -- BuiltTransformationConfiguration -> BuiltTransformationRowId.
        ,BuiltTransformationRowId  INT                NOT NULL
        ,OutputName                VARCHAR(256)       NOT NULL
        ,ColumnName                VARCHAR(256)       NULL
        ,Role                      VARCHAR(20)        NOT NULL
        ,NodeNumber                INT                NOT NULL
        ,ParentNodeNumber          INT                NULL
        ,Position                  INT                NOT NULL DEFAULT 0
        ,Operator                  VARCHAR(50)        NOT NULL
        ,NodeName                  VARCHAR(256)       NULL
        ,NumberValue               DECIMAL(38,18)     NULL
        ,FlagValue                 BIT                NULL
        ,Places                    INT                NULL
        ,Mode                      VARCHAR(30)        NULL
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
        ,CONSTRAINT PK_BuiltTransformationConfigurationTableOutputNode PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_BuiltTransformationConfigurationTableOutputNode_BuiltTransformationConfiguration FOREIGN KEY (BuiltTransformationRowId) REFERENCES transform.BuiltTransformationConfiguration(RowId)
    );
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutputNode_BuiltTransformationRowId
    ON transform.BuiltTransformationConfigurationTableOutputNode(BuiltTransformationRowId);
GO

CREATE UNIQUE INDEX UX_BuiltTransformationConfigurationTableOutputNode_OutputName_ColumnName_Role_NodeNumber_Current
    ON transform.BuiltTransformationConfigurationTableOutputNode(BuiltTransformationRowId, OutputName, ColumnName, Role, NodeNumber)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_BuiltTransformationConfigurationTableOutputNode_TenantId
    ON transform.BuiltTransformationConfigurationTableOutputNode(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One piece of a formula of a table output. Role says which formula: Column (the formula of ColumnName), Where (the row condition) or Count (the row count). NodeNumber identifies the piece within its formula; ParentNodeNumber is its parent (null for the root) and Position its place among the parents operands.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'BuiltTransformationConfigurationTableOutputNode';
GO
