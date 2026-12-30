-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformSortField for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1109 (pipeline loads, epic FDW-1106, contract v1 transforms[].sort). One row per sort field of a Sort transform,
-- ordered by Ordinal: the first row is the primary sort key. Direction is a SortDirections option name (Ascending or
-- Descending). A cascade child of data.GraphDataSetStage, like data.GraphDataSetStageGroupByField. The key fields of a
-- LatestBy or Distinct transform are NOT stored here: they reuse data.GraphDataSetStageGroupByField, and the order column
-- and keep rule of a LatestBy live on data.GraphDataSetStage (OrderField, KeepRule).
-- Why no DEFAULT on Direction: a sort field states its direction, nothing guesses one. The engine refuses a Sort whose
-- direction is not a SortDirections option; a duplicate Ordinal or a repeated field is refused by the pipeline validator.
CREATE TABLE data.GraphDataSetStageSortField
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
        ,[Name]                                VARCHAR(256)          NOT NULL
        ,FieldName                             VARCHAR(256)          NOT NULL
        ,Direction                             VARCHAR(20)           NOT NULL
        ,Ordinal                               INT                   NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetStageSortField_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageSortField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageSortField_Id
    ON data.GraphDataSetStageSortField(Id);
GO

CREATE INDEX IX_GraphDataSetStageSortField_IsCurrent
    ON data.GraphDataSetStageSortField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageSortField_IsDeleted
    ON data.GraphDataSetStageSortField(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageSortField_GraphDataSetStageRowId
    ON data.GraphDataSetStageSortField(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageSortField_Id_Current
    ON data.GraphDataSetStageSortField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageSortField_TenantId
    ON data.GraphDataSetStageSortField(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Graph data set stage sort field: a field and direction of a Sort transform, ordered by ordinal', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageSortField';
GO
