CREATE TABLE workflow.Workflow
    (
         RowId                              INT IDENTITY(1,1) NOT NULL
        ,Id                                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                             VARCHAR(256)       NOT NULL
        ,SecretManagerName                  VARCHAR(256)      NULL
        ,SecretKeyName                      VARCHAR(256)      NULL
        ,MaxConcurrentExecutions            INT                NOT NULL DEFAULT 10
        ,DefaultExecutionTimeout            BIGINT             NOT NULL DEFAULT 36000000000
        ,EnableCompensation                 BIT                NOT NULL DEFAULT 0
        ,EnablePersistence                  BIT                NOT NULL DEFAULT 0
        ,PersistenceStorageConnectionName   VARCHAR(200)      NULL
        ,EnableTracing                      BIT                NOT NULL DEFAULT 0
        ,StartStateId                       UNIQUEIDENTIFIER   NULL
        ,ErrorStateId                       UNIQUEIDENTIFIER   NULL
        ,TimeoutSeconds                     INT                NULL
        ,RetryPolicy                        VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                          BIT                NOT NULL DEFAULT 1
        ,IsDeleted                          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                      DATETIMEOFFSET     NULL
        ,CreateDate                         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Workflow PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Workflow_Id
    ON workflow.Workflow(Id);
GO

CREATE INDEX IX_Workflow_IsCurrent
    ON workflow.Workflow(IsCurrent);
GO

CREATE INDEX IX_Workflow_IsDeleted
    ON workflow.Workflow(IsDeleted);
GO

CREATE INDEX IX_Workflow_Name
    ON workflow.Workflow([Name]);
GO

CREATE UNIQUE INDEX UX_Workflow_Id_Current
    ON workflow.Workflow(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Workflow_Name_Tenant_Current
    ON workflow.Workflow([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Workflow_Name_Global_Current
    ON workflow.Workflow([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Workflow_TenantId
    ON workflow.Workflow(TenantId);
GO
