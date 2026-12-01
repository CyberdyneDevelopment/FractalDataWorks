-- FDW-1884. One mapping of a webhook trigger: the value found at BodyPath in the JSON body of a call becomes the pipeline parameter ParameterName. BodyPath is a dotted path of property names (order.region); a value that is a JSON array becomes the text of a list parameter. A parameter with no mapping is not supplied by the call. Ordinal keeps the order the creator wrote them in. There is no default value: a path that finds nothing supplies nothing, and the pipeline's own rules (required, type) decide whether the run starts.
CREATE TABLE pipe.WebhookTriggerParameterMap
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,Ordinal                               INT                   NOT NULL
        ,BodyPath                              VARCHAR(400)          NOT NULL
        ,ParameterName                         VARCHAR(128)          NOT NULL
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
        -- FDW-4239: the Id of the webhook trigger, which a save of the trigger keeps. Last in the table, where the in-place migration puts it.
        ,WebhookTriggerConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WebhookTriggerParameterMap PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WebhookTriggerParameterMap_Id
    ON pipe.WebhookTriggerParameterMap(Id);
GO

CREATE INDEX IX_WebhookTriggerParameterMap_IsCurrent
    ON pipe.WebhookTriggerParameterMap(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WebhookTriggerParameterMap_IsDeleted
    ON pipe.WebhookTriggerParameterMap(IsDeleted);
GO

CREATE INDEX IX_WebhookTriggerParameterMap_WebhookTriggerConfigurationId
    ON pipe.WebhookTriggerParameterMap(WebhookTriggerConfigurationId);
GO

CREATE UNIQUE INDEX UX_WebhookTriggerParameterMap_Id_Current
    ON pipe.WebhookTriggerParameterMap(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_WebhookTriggerParameterMap_ParameterName_Current
    ON pipe.WebhookTriggerParameterMap(WebhookTriggerConfigurationId, ParameterName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WebhookTriggerParameterMap_TenantId
    ON pipe.WebhookTriggerParameterMap(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A mapping of a webhook trigger from a path in the call body to a pipeline parameter (FDW-1884).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'WebhookTriggerParameterMap';
GO

-- FDW-4239: the column holds the Id of pipe.WebhookTriggerConfiguration, not its RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'pipe.WebhookTriggerConfiguration',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'WebhookTriggerParameterMap',
    @level2type = N'COLUMN', @level2name = N'WebhookTriggerConfigurationId';
GO
