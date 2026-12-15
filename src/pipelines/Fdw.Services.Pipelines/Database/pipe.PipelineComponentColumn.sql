-- FDW-1396. One column of a component setting that is a list of columns (join and lookup keys, a destination's key, compare and write columns), in order.
CREATE TABLE pipe.PipelineComponentColumn
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                 INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,Ordinal                                INT                    NOT NULL
        ,ColumnName                             VARCHAR(256)           NOT NULL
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
        ,CONSTRAINT FK_PipelineComponentColumn_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT PK_PipelineComponentColumn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentColumn_Id
    ON pipe.PipelineComponentColumn(Id);
GO

CREATE INDEX IX_PipelineComponentColumn_IsCurrent
    ON pipe.PipelineComponentColumn(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentColumn_IsDeleted
    ON pipe.PipelineComponentColumn(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentColumn_PipelineComponentRowId
    ON pipe.PipelineComponentColumn(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentColumn_Id_Current
    ON pipe.PipelineComponentColumn(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentColumn_PipelineComponentRowId_SettingName_Ordinal_Current
    ON pipe.PipelineComponentColumn(PipelineComponentRowId, SettingName, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentColumn_TenantId
    ON pipe.PipelineComponentColumn(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One column of a component setting that is an ordered list of columns (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentColumn';
GO
