-- The PipelineRuns domain: one row per host, named for the host (its application name, as its hst.Host row is), naming which implementation states
-- where the host keeps its pipeline runs. Read on the server tier when the host starts, because the pipeline registrations decide from it which background
-- services the host runs. A host with no row names no operational store and carries out no runs.
CREATE TABLE hst.PipelineRuns
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER  NOT NULL
        ,[Name]              VARCHAR(1000)     NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,TenantId            UNIQUEIDENTIFIER  NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER  NULL
        ,IsCurrent           BIT               NOT NULL DEFAULT 1
        ,IsDeleted           BIT               NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET    NULL
        ,CreateDate          DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_PipelineRuns PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineRuns_Id
    ON hst.PipelineRuns(Id);
GO
CREATE INDEX IX_PipelineRuns_IsCurrent ON hst.PipelineRuns(IsCurrent);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The PipelineRuns domain -- one row per host, named for the host, naming which implementation states the operational store the host keeps its runs in and whether it takes up queued runs.',
    @level0type = N'SCHEMA', @level0name = N'hst',
    @level1type = N'TABLE',  @level1name = N'PipelineRuns';
GO
