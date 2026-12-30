CREATE TABLE hst.HostPipelineRunsConfiguration
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER  NOT NULL
        ,PipelineRunsRowId      INT               NOT NULL
        ,OperationalConnection  VARCHAR(200)      NOT NULL
        ,HostsRuns              BIT               NOT NULL
        ,HostsQueuedRuns        BIT               NOT NULL
        ,TenantId               UNIQUEIDENTIFIER  NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER  NULL
        ,IsCurrent              BIT               NOT NULL DEFAULT 1
        ,IsDeleted              BIT               NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET    NULL
        ,CreateDate             DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_HostPipelineRunsConfiguration_PipelineRuns FOREIGN KEY (PipelineRunsRowId) REFERENCES hst.PipelineRuns(RowId)
        ,CONSTRAINT PK_HostPipelineRunsConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HostPipelineRunsConfiguration_IsCurrent ON hst.HostPipelineRunsConfiguration(IsCurrent);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HostPipelineRunsConfiguration_Id
    ON hst.HostPipelineRunsConfiguration(Id);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PipelineRunsRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HostPipelineRunsConfiguration_PipelineRunsRowId
    ON hst.HostPipelineRunsConfiguration(PipelineRunsRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The host implementation of the PipelineRuns domain: the operational store a host keeps its runs in, and whether it takes up queued runs.',
    @level0type = N'SCHEMA', @level0name = N'hst',
    @level1type = N'TABLE',  @level1name = N'HostPipelineRunsConfiguration';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The data store the host''s runs, run requests, audit, execution and quality rows live in (OpsDb in the reference hosts). Required: a row that names none stops the host.',
    @level0type = N'SCHEMA', @level0name = N'hst',
    @level1type = N'TABLE',  @level1name = N'HostPipelineRunsConfiguration',
    @level2type = N'COLUMN', @level2name = N'OperationalConnection';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Whether the host carries out pipeline runs. 1 for a host that starts, answers and carries out runs; 0 for a host that keeps rows in the operational store without running pipelines (an API serving the history, quality and audit routes only).',
    @level0type = N'SCHEMA', @level0name = N'hst',
    @level1type = N'TABLE',  @level1name = N'HostPipelineRunsConfiguration',
    @level2type = N'COLUMN', @level2name = N'HostsRuns';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Whether the host takes up queued runs, times their escalations and sweeps the watched pipelines. 1 for the host that carries out the queued runs; 0 for a host that carries out runs at once beside it, which would otherwise run them twice.',
    @level0type = N'SCHEMA', @level0name = N'hst',
    @level1type = N'TABLE',  @level1name = N'HostPipelineRunsConfiguration',
    @level2type = N'COLUMN', @level2name = N'HostsQueuedRuns';
GO
