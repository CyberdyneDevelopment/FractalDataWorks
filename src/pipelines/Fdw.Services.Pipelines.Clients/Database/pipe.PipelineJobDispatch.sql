-- The PipelineJobDispatch domain: the host's default connection for pipeline job requests (FDW-9891). Read on the server tier; the store holds one
-- current row. A store with none, or with more than one, refuses the request with its code.
CREATE TABLE pipe.PipelineJobDispatch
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
        ,CONSTRAINT PK_PipelineJobDispatch PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineJobDispatch_Id
    ON pipe.PipelineJobDispatch(Id);
GO
CREATE INDEX IX_PipelineJobDispatch_IsCurrent ON pipe.PipelineJobDispatch(IsCurrent);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The PipelineJobDispatch domain -- one current row: which implementation states the connection pipeline job requests go to by default.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineJobDispatch';
GO
