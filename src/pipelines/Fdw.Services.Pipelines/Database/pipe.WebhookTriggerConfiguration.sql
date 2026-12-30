-- FDW-1884. The implementation row of a webhook trigger. PipelineId is the pipeline it starts and PipelineName is that pipeline's name when the trigger was saved (shown, never used to start a run). IsEnabled is stated, never assumed: a disabled trigger answers every call as an unknown one. The secret is never stored: SecretHash is the SHA-256 of it as 64 lowercase hex characters, SecretPrefix its first characters for telling secrets apart, SecretCreatedAt when it was made. Nothing has a default: a trigger that does not say what it starts, whether it is on, or how it is proved is refused. The tenant it runs in is the TenantId of this row.
CREATE TABLE pipe.WebhookTriggerConfiguration
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,WebhookTriggerRowId                   INT                   NOT NULL
        ,PipelineId                            UNIQUEIDENTIFIER      NOT NULL
        ,PipelineName                          VARCHAR(200)          NOT NULL
        ,IsEnabled                             BIT                   NOT NULL
        ,SecretHash                            VARCHAR(128)          NOT NULL
        ,SecretPrefix                          VARCHAR(16)           NOT NULL
        ,SecretCreatedAt                       DATETIMEOFFSET        NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the domain row, which every version of the trigger keeps; the rows that belong to the trigger (its run roles) hold it. Last in the table, where the in-place migration puts it.
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,CONSTRAINT FK_WebhookTriggerConfiguration_WebhookTrigger FOREIGN KEY (WebhookTriggerRowId) REFERENCES pipe.WebhookTrigger(RowId)
        ,CONSTRAINT PK_WebhookTriggerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WebhookTriggerConfiguration_IsCurrent
    ON pipe.WebhookTriggerConfiguration(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WebhookTriggerConfiguration_IsDeleted
    ON pipe.WebhookTriggerConfiguration(IsDeleted);
GO

CREATE INDEX IX_WebhookTriggerConfiguration_WebhookTriggerRowId
    ON pipe.WebhookTriggerConfiguration(WebhookTriggerRowId);
GO

CREATE INDEX IX_WebhookTriggerConfiguration_Id
    ON pipe.WebhookTriggerConfiguration(Id);
GO

-- Why: one current version of a trigger per Id, which is what the rows that hold the Id join to.
CREATE UNIQUE INDEX UX_WebhookTriggerConfiguration_Id_Current
    ON pipe.WebhookTriggerConfiguration(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WebhookTriggerConfiguration_PipelineId
    ON pipe.WebhookTriggerConfiguration(PipelineId);
GO

CREATE INDEX IX_WebhookTriggerConfiguration_TenantId
    ON pipe.WebhookTriggerConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The implementation row of a webhook trigger: the pipeline it starts, whether it is on, and the hash of its secret (FDW-1884).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'WebhookTriggerConfiguration';
GO
