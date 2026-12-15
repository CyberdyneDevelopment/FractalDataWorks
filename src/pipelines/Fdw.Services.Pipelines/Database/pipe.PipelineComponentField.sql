-- FDW-1396. One field mapping of a component setting that is a list of them (Map maps, Lookup bring, a UnionAll input's mapping). InputName names the input a mapping belongs to on a component that maps each input (UnionAll) and is NULL elsewhere. A mapping takes its value from SourceField, or is a constant: ConstantType (a DataTypes option name) is then stated and ConstantText holds the value as text, NULL when null is what is meant.
CREATE TABLE pipe.PipelineComponentField
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                 INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,InputName                              VARCHAR(200)           NULL
        ,Ordinal                                INT                    NOT NULL
        ,TargetField                            VARCHAR(256)           NOT NULL
        ,SourceField                            VARCHAR(256)           NULL
        ,ConstantType                           VARCHAR(50)            NULL
        ,ConstantText                           VARCHAR(4000)          NULL
        -- Why these three (FDW-2000): a Map mapping may also convert the value to a type (TargetType, a data type name), give a null value a
        -- default (DefaultText, as text, read as the target type), and require a value (IsRequired). They are stated by the mapping or left out; the
        -- named Transformations the value goes through are the rows of pipe.PipelineComponentFieldTransformation.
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
        ,CONSTRAINT FK_PipelineComponentField_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT CK_PipelineComponentField_SourceOrConstant CHECK ((SourceField IS NOT NULL AND ConstantType IS NULL AND ConstantText IS NULL) OR (SourceField IS NULL AND ConstantType IS NOT NULL))
        ,CONSTRAINT PK_PipelineComponentField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentField_Id
    ON pipe.PipelineComponentField(Id);
GO

CREATE INDEX IX_PipelineComponentField_IsCurrent
    ON pipe.PipelineComponentField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentField_IsDeleted
    ON pipe.PipelineComponentField(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentField_PipelineComponentRowId
    ON pipe.PipelineComponentField(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentField_Id_Current
    ON pipe.PipelineComponentField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentField_PipelineComponentRowId_SettingName_InputName_Ordinal_Current
    ON pipe.PipelineComponentField(PipelineComponentRowId, SettingName, InputName, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentField_TenantId
    ON pipe.PipelineComponentField(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One field mapping of a component setting that is a list of them: a source field or a typed constant (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentField';
GO
