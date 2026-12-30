-- A child of data.GraphDataSetComponent (FDW-5287), the shape of pipe.PipelineComponentSplitOutput for a Graph data set's component; the original's account of the table follows.
-- FDW-1396. One filtered output of a ConditionalSplit component: the output node's name and the filter expression that sends a row through it. Outputs are tried in Ordinal order.
CREATE TABLE data.GraphDataSetComponentSplitOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetComponentRowId                 INT                    NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetComponentSplitOutput_GraphDataSetComponent FOREIGN KEY (GraphDataSetComponentRowId) REFERENCES data.GraphDataSetComponent(RowId)
        ,CONSTRAINT PK_GraphDataSetComponentSplitOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponentSplitOutput_Id
    ON data.GraphDataSetComponentSplitOutput(Id);
GO

CREATE INDEX IX_GraphDataSetComponentSplitOutput_IsCurrent
    ON data.GraphDataSetComponentSplitOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponentSplitOutput_IsDeleted
    ON data.GraphDataSetComponentSplitOutput(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetComponentSplitOutput_GraphDataSetComponentRowId
    ON data.GraphDataSetComponentSplitOutput(GraphDataSetComponentRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentSplitOutput_Id_Current
    ON data.GraphDataSetComponentSplitOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentSplitOutput_GraphDataSetComponentRowId_Ordinal_Current
    ON data.GraphDataSetComponentSplitOutput(GraphDataSetComponentRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentSplitOutput_GraphDataSetComponentRowId_OutputName_Current
    ON data.GraphDataSetComponentSplitOutput(GraphDataSetComponentRowId, OutputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponentSplitOutput_TenantId
    ON data.GraphDataSetComponentSplitOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One filtered output of a ConditionalSplit component: its name and its filter expression (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetComponentSplitOutput';
GO
