-- FDW-1636. A value supplied for one target column of a destination component instead of, or as well as, the column the rows carry. Ordinal keeps the order the
-- columns were stated in. SourceKind (ValueSourceKinds): Column (SourceField names the source field), NextSequenceValue (SequenceName names the sequence, with its optional SequenceSchema and SequenceDatabase; the ordering columns are
-- the rows of pipe.PipelineComponentValueSourceColumn, so a batch is numbered in a stated order), CurrentTimestamp, or Constant (ConstantValue as text, ConstantDataType the DataTypes option that reads it back). The CHECKs state the
-- constant pair and the sequence qualifiers; the other per-kind rules are validated from the kind's flags.
CREATE TABLE pipe.PipelineComponentValueSource
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                 INT                    NOT NULL
        ,Ordinal                                INT                    NOT NULL
        ,ColumnName                             VARCHAR(200)           NOT NULL
        ,SourceKind                             VARCHAR(50)            NOT NULL
        ,SourceField                            VARCHAR(200)           NULL
        ,SequenceName                           VARCHAR(200)           NULL
        ,SequenceSchema                         VARCHAR(200)           NULL
        ,SequenceDatabase                       VARCHAR(200)           NULL
        ,ConstantValue                          VARCHAR(MAX)           NULL
        ,ConstantDataType                       VARCHAR(50)            NULL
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
        ,CONSTRAINT FK_PipelineComponentValueSource_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT CK_PipelineComponentValueSource_Constant CHECK ((ConstantValue IS NULL AND ConstantDataType IS NULL) OR (ConstantValue IS NOT NULL AND ConstantDataType IS NOT NULL))
        ,CONSTRAINT CK_PipelineComponentValueSource_SequenceQualifier CHECK ((SequenceSchema IS NULL AND SequenceDatabase IS NULL) OR SequenceName IS NOT NULL)
        ,CONSTRAINT PK_PipelineComponentValueSource PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentValueSource_Id
    ON pipe.PipelineComponentValueSource(Id);
GO

CREATE INDEX IX_PipelineComponentValueSource_IsCurrent
    ON pipe.PipelineComponentValueSource(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentValueSource_IsDeleted
    ON pipe.PipelineComponentValueSource(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentValueSource_PipelineComponentRowId
    ON pipe.PipelineComponentValueSource(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentValueSource_Id_Current
    ON pipe.PipelineComponentValueSource(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentValueSource_Ordinal_Current
    ON pipe.PipelineComponentValueSource(PipelineComponentRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentValueSource_Column_Current
    ON pipe.PipelineComponentValueSource(PipelineComponentRowId, ColumnName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentValueSource_TenantId
    ON pipe.PipelineComponentValueSource(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A value supplied for one target column of a destination component: a source field, the next sequence value, the current timestamp or a constant (FDW-1636).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentValueSource';
GO
