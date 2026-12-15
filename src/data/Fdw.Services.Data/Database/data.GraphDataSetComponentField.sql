-- A child of data.GraphDataSetComponent (FDW-5287), the shape of pipe.PipelineComponentField for a Graph data set's component; the original's account of the table follows.
-- FDW-1396. One field mapping of a component setting that is a list of them (Map maps, Lookup bring, a UnionAll input's mapping). InputName names the input a mapping belongs to on a component that maps each input (UnionAll) and is NULL elsewhere. A mapping takes its value from SourceField, or is a constant: ConstantType (a DataTypes option name) is then stated and ConstantText holds the value as text, NULL when null is what is meant.
CREATE TABLE data.GraphDataSetComponentField
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetComponentRowId                 INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,InputName                              VARCHAR(200)           NULL
        ,Ordinal                                INT                    NOT NULL
        ,TargetField                            VARCHAR(256)           NOT NULL
        ,SourceField                            VARCHAR(256)           NULL
        ,ConstantType                           VARCHAR(50)            NULL
        ,ConstantText                           VARCHAR(4000)          NULL
        -- Why these three (FDW-2000): a Map mapping may also convert the value to a type (TargetType, a data type name), give a null value a
        -- default (DefaultText, as text, read as the target type), and require a value (IsRequired). They are stated by the mapping or left out; the
        -- named Transformations the value goes through are the rows of data.GraphDataSetComponentFieldTransformation.
        ,TargetType                             VARCHAR(100)           NULL
        ,DefaultText                            VARCHAR(4000)          NULL
        ,IsRequired                             BIT                    NOT NULL DEFAULT 0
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
        ,CONSTRAINT FK_GraphDataSetComponentField_GraphDataSetComponent FOREIGN KEY (GraphDataSetComponentRowId) REFERENCES data.GraphDataSetComponent(RowId)
        ,CONSTRAINT CK_GraphDataSetComponentField_SourceOrConstant CHECK ((SourceField IS NOT NULL AND ConstantType IS NULL AND ConstantText IS NULL) OR (SourceField IS NULL AND ConstantType IS NOT NULL))
        ,CONSTRAINT PK_GraphDataSetComponentField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponentField_Id
    ON data.GraphDataSetComponentField(Id);
GO

CREATE INDEX IX_GraphDataSetComponentField_IsCurrent
    ON data.GraphDataSetComponentField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponentField_IsDeleted
    ON data.GraphDataSetComponentField(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetComponentField_GraphDataSetComponentRowId
    ON data.GraphDataSetComponentField(GraphDataSetComponentRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentField_Id_Current
    ON data.GraphDataSetComponentField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponentField_GraphDataSetComponentRowId_SettingName_InputName_Ordinal_Current
    ON data.GraphDataSetComponentField(GraphDataSetComponentRowId, SettingName, InputName, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponentField_TenantId
    ON data.GraphDataSetComponentField(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One field mapping of a component setting that is a list of them: a source field or a typed constant (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetComponentField';
GO
