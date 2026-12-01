-- Why: an agent action is STATE — a queued request awaiting review — not versioned
-- configuration, so it follows the non-versioned table shape (conn.ConnectionHealthCheck):
-- RowId holds, and there is no IsCurrent/IsDeleted.
CREATE TABLE agent.AgentAction
    (
         RowId           INT IDENTITY(1,1) NOT NULL
        -- Why: Id is the logical identity of this row, minted by the app via Guid.CreateVersion7()
        -- before INSERT. No DEFAULT — the DB never generates this value.
        ,Id              UNIQUEIDENTIFIER   NOT NULL
        ,AgentKeyId      INT                NOT NULL
        ,AgentLabel      VARCHAR(200)      NOT NULL
        ,UserId          VARCHAR(200)      NOT NULL
        ,Route           VARCHAR(500)      NOT NULL
        ,Method          VARCHAR(10)       NOT NULL
        ,RequestBody     VARCHAR(MAX)      NULL
        ,[Status]        VARCHAR(20)       NOT NULL DEFAULT (N'Pending')
        ,RequestedAt     DATETIMEOFFSET(7)  NOT NULL DEFAULT (sysdatetimeoffset())
        ,ReviewedAt      DATETIMEOFFSET(7)  NULL
        ,ReviewedBy      VARCHAR(200)      NULL
        ,TenantId        UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId UNIQUEIDENTIFIER NULL
        ,CONSTRAINT PK_AgentAction PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_AgentAction_Id
    ON agent.AgentAction(Id);
GO

CREATE INDEX IX_cfg_AgentAction_Status
    ON agent.AgentAction([Status])
    INCLUDE (AgentKeyId, UserId, Route, Method, RequestedAt);
GO

CREATE INDEX IX_cfg_AgentAction_AgentKeyId
    ON agent.AgentAction(AgentKeyId);
GO

-- Table description
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Queued mutating requests from AI agents pending human review and approval.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Physical row identity and primary key. Foreign keys reference this column.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Logical identity, minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to cfg.AgentKey — the agent key that submitted this action.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'AgentKeyId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Human-readable label of the agent key (e.g. "mike - claude code").',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'AgentLabel';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'UserId of the user this agent acts on behalf of.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'UserId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'The HTTP path of the intercepted request (e.g. /data-sets, /schedules).',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'Route';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'HTTP method of the intercepted request (POST, PUT, PATCH, DELETE).',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'Method';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'JSON-serialized request body of the intercepted request. NULL for bodyless methods.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'RequestBody';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Review status: Pending, Approved, or Denied.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'Status';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when the agent submitted this action.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'RequestedAt';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when a human approved or denied this action. NULL while Pending.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'ReviewedAt';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'UserId of the human who reviewed this action. NULL while Pending.',
    @level0type = N'SCHEMA', @level0name = N'agent',
    @level1type = N'TABLE',  @level1name = N'AgentAction',
    @level2type = N'COLUMN', @level2name = N'ReviewedBy';
GO
