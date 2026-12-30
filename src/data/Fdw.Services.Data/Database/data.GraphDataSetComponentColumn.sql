-- A child of data.GraphDataSetComponent (FDW-5287), the shape of pipe.PipelineComponentColumn for a Graph data set's component; the original's account of the table follows.
-- FDW-1396. One column of a component setting that is a list of columns (join and lookup keys, a destination's key, compare and write columns), in order.
CREATE TABLE data.GraphDataSetComponentColumn
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetComponentRowId                 INT                    NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetComponentColumn_GraphDataSetComponent FOREIGN KEY (GraphDataSetComponentRowId) REFERENCES data.GraphDataSetComponent(RowId)
        ,CONSTRAINT PK_GraphDataSetComponentColumn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponentColumn_Id
    ON data.GraphDataSetComponentColumn(Id);
GO

CREATE INDEX IX_GraphDataSetComponentColumn_IsCurrent
    ON data.GraphDataSetComponentColumn(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponentColumn_IsDeleted
    ON data.GraphDataSetComponentColumn(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetComponentColumn_GraphDataSetComponentRowId
    ON data.GraphDataSetComponentColumn(GraphDataSetComponentRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentColumn_Id_Current
    ON data.GraphDataSetComponentColumn(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentColumn_GraphDataSetComponentRowId_SettingName_Ordinal_Current
    ON data.GraphDataSetComponentColumn(GraphDataSetComponentRowId, SettingName, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponentColumn_TenantId
    ON data.GraphDataSetComponentColumn(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One column of a component setting that is an ordered list of columns (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetComponentColumn';
GO
