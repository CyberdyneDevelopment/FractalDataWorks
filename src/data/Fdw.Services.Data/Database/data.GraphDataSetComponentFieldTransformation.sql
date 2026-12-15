-- A child of data.GraphDataSetComponent (FDW-5287), the shape of pipe.PipelineComponentFieldTransformation for a Graph data set's component; the original's account of the table follows.
-- FDW-2000. One row per Transformation a mapping of a Map applies, ordered by Ordinal (counted from 1): the value of the mapping goes
-- through the named Transformations (the transform.Transformation domain of FDW-846) in that order, before the TargetType conversion. A
-- cascade child of data.GraphDataSetComponentField, like data.GraphDataSetComponentColumn is of data.GraphDataSetComponent. It mirrors
-- transform.FieldMappingTransformation, which attaches the same chain to a DATA SET field mapping: a factless fact (keys and order only).
-- What a transformation does, and its parameters, live on the transformation itself, not here.
-- Why TransformationId (the Id, not the name): a relationship is a configured key, and a name can be renamed. The wire carries the name or
-- the id and the API resolves it to this Id when the pipeline is saved. A name that stops resolving fails the run naming it; nothing is
-- skipped and no transformation is assumed.
-- Why no DEFAULT on Ordinal or TransformationId: whoever states the chain states both.
CREATE TABLE data.GraphDataSetComponentFieldTransformation
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetComponentFieldRowId    INT                   NOT NULL
        ,TransformationId                      UNIQUEIDENTIFIER      NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetComponentFieldTransformation_GraphDataSetComponentField FOREIGN KEY (GraphDataSetComponentFieldRowId) REFERENCES data.GraphDataSetComponentField(RowId)
        ,CONSTRAINT FK_GraphDataSetComponentFieldTransformation_Transformation FOREIGN KEY (TransformationId) REFERENCES transform.Transformation(Id)
        ,CONSTRAINT PK_GraphDataSetComponentFieldTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_Id
    ON data.GraphDataSetComponentFieldTransformation(Id);
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_IsCurrent
    ON data.GraphDataSetComponentFieldTransformation(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_IsDeleted
    ON data.GraphDataSetComponentFieldTransformation(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_GraphDataSetComponentFieldRowId
    ON data.GraphDataSetComponentFieldTransformation(GraphDataSetComponentFieldRowId);
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_TransformationId
    ON data.GraphDataSetComponentFieldTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentFieldTransformation_Id_Current
    ON data.GraphDataSetComponentFieldTransformation(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentFieldTransformation_Field_Ordinal_Current
    ON data.GraphDataSetComponentFieldTransformation(GraphDataSetComponentFieldRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponentFieldTransformation_TenantId
    ON data.GraphDataSetComponentFieldTransformation(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Graph data set component field transformation: a named Transformation a mapping of a Map applies, in Ordinal order (FDW-2000). A factless fact: keys and order only', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetComponentFieldTransformation';
GO
