-- FDW-1396 (graph pipelines, feature FDW-1379). The implementation row of a Graph pipeline: its components, links and dropped outputs hang off it. LinkCapacity has no default: a run states how many batches a link buffers, and a row that does not is refused. RequireApprovalToRun says a run of the pipeline waits until someone who holds pipelines:approve approves it (FDW-1937); NOT NULL, no default, like IsEnabled. MaxParallelRuns is how many runs of the pipeline may run at once and OverflowBehavior is the OverflowBehaviors option name that says what happens to a run triggered while that many are active (FDW-3117); both NOT NULL, no default. DelayedStartSeconds, DelayedStartTimeOfDay (HH:mm, 24 hours) and DelayedStartTimeZoneId say when a run held by the DelayedStart behavior starts (FDW-3129): with DelayedStart exactly one of a delay in seconds or a time of day, and the time zone that time of day is read in; with any other behavior none of the three. All three are NULL otherwise, and no value is assumed.
CREATE TABLE pipe.GraphPipelineConfiguration
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,PipelineRowId                          INT                    NOT NULL
        ,IsEnabled                              BIT                    NOT NULL
        ,LinkCapacity                           INT                    NOT NULL
        ,RequireApprovalToRun                   BIT                    NOT NULL
        ,MaxParallelRuns                        INT                    NOT NULL
        ,OverflowBehavior                       VARCHAR(100)           NOT NULL
        ,DelayedStartSeconds                    INT                    NULL
        ,DelayedStartTimeOfDay                  VARCHAR(5)             NULL
        ,DelayedStartTimeZoneId                 VARCHAR(100)           NULL
        -- FDW-3379: a template is an ordinary pipeline marked as one; it is never triggered or scheduled. TemplateName and TemplateVersion say which template a pipeline
        -- was made from and the version of it (the time the template was last changed); both are set or both are NULL.
        ,IsTemplate                             BIT                    NOT NULL
        ,TemplateName                           VARCHAR(256)           NULL
        ,TemplateVersion                        DATETIMEOFFSET         NULL
        -- FDW-3864: set only by the failure rule's DisablePipeline consequence, in the save that disables the pipeline: when it did so and the run whose end made the rule fire (the record of
        -- why is an event on that run). Both NULL otherwise; a save by a person never carries them, so it clears them.
        ,DisabledByFailureRuleAt                DATETIMEOFFSET         NULL
        ,DisabledByFailureRuleRunId             UNIQUEIDENTIFIER       NULL
        ,OrgId                                  UNIQUEIDENTIFIER       NULL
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
        -- Why these four (FDW-6141): what a pipeline states about how its runs are claimed, limited and recovered. The first three are the pipeline LAYER's facts (the layer reads
        -- them through IClaimKeyPipelineConfiguration, IHalfDoneRulePipelineConfiguration and IRunTimeLimitPipelineConfiguration), MaxSteps is a graph fact. NULL because a Graph
        -- pipeline need state none and rows written before 1.6.0 state none; an Interactive pipeline must state HalfDoneRule, MaxRunSeconds, MaxSteps and ClaimKeyTemplate (the pipeline type
        -- requires them, and the save refuses a row that leaves one out: a table cannot see the implementation on pipe.Pipeline). No DDL default.
        ,ClaimKeyTemplate                       VARCHAR(500)          NULL
        ,HalfDoneRule                           VARCHAR(50)           NULL
        ,MaxRunSeconds                          INT                   NULL
        ,MaxSteps                               INT                   NULL
        ,CONSTRAINT FK_GraphPipelineConfiguration_Pipeline FOREIGN KEY (PipelineRowId) REFERENCES pipe.Pipeline(RowId)
        ,CONSTRAINT CK_GraphPipelineConfiguration_LinkCapacity CHECK (LinkCapacity >= 1)
        ,CONSTRAINT CK_GraphPipelineConfiguration_MaxRunSeconds CHECK (MaxRunSeconds IS NULL OR MaxRunSeconds >= 1)
        ,CONSTRAINT CK_GraphPipelineConfiguration_MaxSteps CHECK (MaxSteps IS NULL OR MaxSteps >= 1)
        ,CONSTRAINT CK_GraphPipelineConfiguration_MaxParallelRuns CHECK (MaxParallelRuns >= 1)
        ,CONSTRAINT CK_GraphPipelineConfiguration_DelayedStartSeconds CHECK (DelayedStartSeconds IS NULL OR DelayedStartSeconds >= 1)
        ,CONSTRAINT CK_GraphPipelineConfiguration_DelayedStartTimeOfDay CHECK (DelayedStartTimeOfDay IS NULL OR DelayedStartTimeOfDay LIKE '[0-2][0-9]:[0-5][0-9]')
        ,CONSTRAINT CK_GraphPipelineConfiguration_DelayedStart CHECK
            (
                (OverflowBehavior = 'DelayedStart'
                    AND ((DelayedStartSeconds IS NOT NULL AND DelayedStartTimeOfDay IS NULL AND DelayedStartTimeZoneId IS NULL)
                      OR (DelayedStartSeconds IS NULL AND DelayedStartTimeOfDay IS NOT NULL AND DelayedStartTimeZoneId IS NOT NULL)))
                OR (OverflowBehavior <> 'DelayedStart'
                    AND DelayedStartSeconds IS NULL AND DelayedStartTimeOfDay IS NULL AND DelayedStartTimeZoneId IS NULL)
            )
        ,CONSTRAINT CK_GraphPipelineConfiguration_Template CHECK ((TemplateName IS NULL AND TemplateVersion IS NULL) OR (TemplateName IS NOT NULL AND TemplateVersion IS NOT NULL))
        ,CONSTRAINT CK_GraphPipelineConfiguration_DisabledByFailureRule CHECK ((DisabledByFailureRuleAt IS NULL AND DisabledByFailureRuleRunId IS NULL) OR (DisabledByFailureRuleAt IS NOT NULL AND DisabledByFailureRuleRunId IS NOT NULL))
        ,CONSTRAINT PK_GraphPipelineConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphPipelineConfiguration_IsCurrent
    ON pipe.GraphPipelineConfiguration(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphPipelineConfiguration_IsDeleted
    ON pipe.GraphPipelineConfiguration(IsDeleted);
GO

CREATE INDEX IX_GraphPipelineConfiguration_PipelineRowId
    ON pipe.GraphPipelineConfiguration(PipelineRowId);
GO

CREATE INDEX IX_GraphPipelineConfiguration_OrgId
    ON pipe.GraphPipelineConfiguration(OrgId);
GO

CREATE INDEX IX_GraphPipelineConfiguration_TenantId
    ON pipe.GraphPipelineConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The implementation row of a Graph pipeline: its components, links and dropped outputs hang off it (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'GraphPipelineConfiguration';
GO
