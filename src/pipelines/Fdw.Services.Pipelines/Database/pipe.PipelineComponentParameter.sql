-- FDW-1403 (FDW-2041: a child of the component, not of a step). One value an Execute pipeline component gives a parameter of the pipeline it starts, written as text; it may use the reserved variables of a run and the variables in scope in double braces.
CREATE TABLE pipe.PipelineComponentParameter
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                      INT                    NOT NULL
        ,ParameterName                          VARCHAR(256)           NOT NULL
        ,ValueText                              VARCHAR(4000)          NOT NULL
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
        ,CONSTRAINT FK_PipelineComponentParameter_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT PK_PipelineComponentParameter PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentParameter_Id
    ON pipe.PipelineComponentParameter(Id);
GO

CREATE INDEX IX_PipelineComponentParameter_IsCurrent
    ON pipe.PipelineComponentParameter(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentParameter_IsDeleted
    ON pipe.PipelineComponentParameter(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentParameter_PipelineComponentRowId
    ON pipe.PipelineComponentParameter(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentParameter_Id_Current
    ON pipe.PipelineComponentParameter(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentParameter_PipelineComponentRowId_ParameterName_Current
    ON pipe.PipelineComponentParameter(PipelineComponentRowId, ParameterName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentParameter_TenantId
    ON pipe.PipelineComponentParameter(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One value an Execute pipeline component gives a parameter of the pipeline it starts (FDW-1403).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentParameter';
GO
