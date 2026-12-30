CREATE TABLE transform.FieldMappingTransformation
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        -- Why an Id on a factless fact: the configuration save/delete path versions and retires a row
        -- by ONE logical key, and the pair below is two. The Id carries no fact; the pair stays unique
        -- per current row (UX_FieldMappingTransformation_Mapping_Transformation_Current).
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,DataSetFieldMappingId      UNIQUEIDENTIFIER   NOT NULL
        ,TransformationId           UNIQUEIDENTIFIER   NOT NULL
        -- Why the only non-key column: this is a factless fact -- it records that a field mapping
        -- applies a transformation, and in which order. What the transformation does lives on its
        -- implementation, not here.
        ,Ordinal                    INT                NOT NULL
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_FieldMappingTransformation PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_FieldMappingTransformation_Transformation FOREIGN KEY (TransformationId) REFERENCES transform.Transformation(Id)
    );
GO

CREATE UNIQUE INDEX UX_FieldMappingTransformation_Id_Current
    ON transform.FieldMappingTransformation(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_FieldMappingTransformation_Mapping_Transformation_Current
    ON transform.FieldMappingTransformation(DataSetFieldMappingId, TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_FieldMappingTransformation_DataSetFieldMappingId
    ON transform.FieldMappingTransformation(DataSetFieldMappingId);
GO

CREATE INDEX IX_FieldMappingTransformation_TransformationId
    ON transform.FieldMappingTransformation(TransformationId);
GO

-- Why not unique: a reorder re-saves each attachment in turn, so two current rows share an Ordinal
-- for a moment. Ordinal only sorts the chain.
CREATE INDEX IX_FieldMappingTransformation_Mapping_Ordinal
    ON transform.FieldMappingTransformation(DataSetFieldMappingId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_FieldMappingTransformation_TenantId
    ON transform.FieldMappingTransformation(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_FieldMappingTransformation_Id
    ON transform.FieldMappingTransformation(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A field mapping applies a transformation, in Ordinal order (FDW-846). Keys and order only -- a factless fact (Id is the single logical key the configuration write path needs). Replaces FieldMappingTransform, which carried the operation and its parameters on the attachment itself.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'FieldMappingTransformation';
GO
