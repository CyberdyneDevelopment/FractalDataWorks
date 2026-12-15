CREATE TABLE pipe.PipelineJobDispatchConfiguration
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER  NOT NULL
        ,PipelineJobDispatchRowId    INT               NOT NULL
        ,DefaultConnectionName       VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT FK_PipelineJobDispatchConfiguration_PipelineJobDispatch FOREIGN KEY (PipelineJobDispatchRowId) REFERENCES pipe.PipelineJobDispatch(RowId)
        ,CONSTRAINT PK_PipelineJobDispatchConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineJobDispatchConfiguration_IsCurrent ON pipe.PipelineJobDispatchConfiguration(IsCurrent);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The implementation of the PipelineJobDispatch domain: the HTTP connection pipeline job requests go to.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineJobDispatchConfiguration';
GO
EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The HTTP connection pipeline job requests go to when nothing states another. Required.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineJobDispatchConfiguration',
    @level2type = N'COLUMN', @level2name = N'DefaultConnectionName';
GO
