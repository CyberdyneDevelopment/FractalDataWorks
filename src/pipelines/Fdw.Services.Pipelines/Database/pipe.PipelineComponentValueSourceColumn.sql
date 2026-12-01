-- FDW-1636. One ordering column of a NextSequenceValue value source of a destination component, in Ordinal order.
CREATE TABLE pipe.PipelineComponentValueSourceColumn
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentValueSourceRowId      INT                    NOT NULL
        ,Ordinal                                INT                    NOT NULL
        ,ColumnName                             VARCHAR(200)           NOT NULL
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
        ,CONSTRAINT FK_PipelineComponentValueSourceColumn_PipelineComponentValueSource FOREIGN KEY (PipelineComponentValueSourceRowId) REFERENCES pipe.PipelineComponentValueSource(RowId)
        ,CONSTRAINT PK_PipelineComponentValueSourceColumn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentValueSourceColumn_Id
    ON pipe.PipelineComponentValueSourceColumn(Id);
GO

CREATE INDEX IX_PipelineComponentValueSourceColumn_IsCurrent
    ON pipe.PipelineComponentValueSourceColumn(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentValueSourceColumn_IsDeleted
    ON pipe.PipelineComponentValueSourceColumn(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentValueSourceColumn_PipelineComponentValueSourceRowId
    ON pipe.PipelineComponentValueSourceColumn(PipelineComponentValueSourceRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentValueSourceColumn_Id_Current
    ON pipe.PipelineComponentValueSourceColumn(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentValueSourceColumn_Ordinal_Current
    ON pipe.PipelineComponentValueSourceColumn(PipelineComponentValueSourceRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentValueSourceColumn_TenantId
    ON pipe.PipelineComponentValueSourceColumn(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One ordering column of a sequenced value source of a destination component (FDW-1636).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentValueSourceColumn';
GO
