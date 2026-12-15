-- FDW-1396. One filtered output of a ConditionalSplit component: the output node's name and the filter expression that sends a row through it. Outputs are tried in Ordinal order.
CREATE TABLE pipe.PipelineComponentSplitOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                 INT                    NOT NULL
        ,Ordinal                                INT                    NOT NULL
        ,OutputName                             VARCHAR(200)           NOT NULL
        ,FilterExpression                       VARCHAR(2000)          NOT NULL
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
        ,CONSTRAINT FK_PipelineComponentSplitOutput_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT PK_PipelineComponentSplitOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentSplitOutput_Id
    ON pipe.PipelineComponentSplitOutput(Id);
GO

CREATE INDEX IX_PipelineComponentSplitOutput_IsCurrent
    ON pipe.PipelineComponentSplitOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentSplitOutput_IsDeleted
    ON pipe.PipelineComponentSplitOutput(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentSplitOutput_PipelineComponentRowId
    ON pipe.PipelineComponentSplitOutput(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentSplitOutput_Id_Current
    ON pipe.PipelineComponentSplitOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentSplitOutput_PipelineComponentRowId_Ordinal_Current
    ON pipe.PipelineComponentSplitOutput(PipelineComponentRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentSplitOutput_PipelineComponentRowId_OutputName_Current
    ON pipe.PipelineComponentSplitOutput(PipelineComponentRowId, OutputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentSplitOutput_TenantId
    ON pipe.PipelineComponentSplitOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One filtered output of a ConditionalSplit component: its name and its filter expression (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentSplitOutput';
GO
