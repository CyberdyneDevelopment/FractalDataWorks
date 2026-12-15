-- FDW-1109 (pipeline loads, epic FDW-1106, contract v1 transforms[].sort). One row per sort field of a Sort transform,
-- ordered by Ordinal: the first row is the primary sort key. Direction is a SortDirections option name (Ascending or
-- Descending). A cascade child of pipe.PipelineTransform, like pipe.PipelineTransformGroupByField. The key fields of a
-- LatestBy or Distinct transform are NOT stored here: they reuse pipe.PipelineTransformGroupByField, and the order column
-- and keep rule of a LatestBy live on pipe.PipelineTransform (OrderField, KeepRule).
-- Why no DEFAULT on Direction: a sort field states its direction, nothing guesses one. The engine refuses a Sort whose
-- direction is not a SortDirections option; a duplicate Ordinal or a repeated field is refused by the pipeline validator.
CREATE TABLE pipe.PipelineTransformSortField
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineTransformRowId                INT                   NOT NULL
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
        ,CONSTRAINT FK_PipelineTransformSortField_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformSortField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformSortField_Id
    ON pipe.PipelineTransformSortField(Id);
GO

CREATE INDEX IX_PipelineTransformSortField_IsCurrent
    ON pipe.PipelineTransformSortField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformSortField_IsDeleted
    ON pipe.PipelineTransformSortField(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformSortField_PipelineTransformRowId
    ON pipe.PipelineTransformSortField(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformSortField_Id_Current
    ON pipe.PipelineTransformSortField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformSortField_TenantId
    ON pipe.PipelineTransformSortField(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Pipeline transform sort field: a field and direction of a Sort transform, ordered by ordinal', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformSortField';
GO
