CREATE TABLE transform.ChainDefinition
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ChainId                  VARCHAR(256)      NOT NULL
        ,[Name]                   VARCHAR(256)      NOT NULL
        ,Category                 VARCHAR(100)      NOT NULL
        ,SchemaVersion            INT                NOT NULL DEFAULT 1
        ,Version                  VARCHAR(50)       NOT NULL DEFAULT '1.0'
        ,IsEnabled                BIT                NOT NULL DEFAULT 1
        ,MaxParallelism           INT                NULL
        ,ContinueOnError          BIT                NOT NULL DEFAULT 0
        ,ChainTimeoutSeconds      INT                NULL
        ,CalculationTimeoutSeconds INT               NULL
        ,MemoryLimitMB            BIGINT             NULL
        ,EnableCaching            BIT                NOT NULL DEFAULT 0
        ,CacheDurationSeconds     INT                NULL
        ,PreferStreaming           BIT                NOT NULL DEFAULT 0
        ,CreatedAt                DATETIME2          NOT NULL DEFAULT (sysutcdatetime())
        ,ModifiedAt               DATETIME2          NULL
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_ChainDefinition PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ChainDefinition_Id
    ON transform.ChainDefinition(Id);
GO

CREATE INDEX IX_ChainDefinition_IsCurrent
    ON transform.ChainDefinition(IsCurrent);
GO

CREATE INDEX IX_ChainDefinition_IsDeleted
    ON transform.ChainDefinition(IsDeleted);
GO

CREATE INDEX IX_ChainDefinition_Name
    ON transform.ChainDefinition([Name]);
GO

CREATE UNIQUE INDEX UX_ChainDefinition_Id_Current
    ON transform.ChainDefinition(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ChainDefinition_Name_Tenant_Current
    ON transform.ChainDefinition([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_ChainDefinition_Name_Global_Current
    ON transform.ChainDefinition([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ChainDefinition_TenantId
    ON transform.ChainDefinition(TenantId);
GO
