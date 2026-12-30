-- Why: Maps a source value onto a declared one, for a bind that needed translating.
CREATE TABLE data.DataSetFieldValueMap
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldId            UNIQUEIDENTIFIER   NOT NULL
        ,DataSetFieldRowId         INT                NOT NULL
        ,SourceValue        VARCHAR(400)      NOT NULL
        ,TargetValue        VARCHAR(400)      NOT NULL
        ,Ordinal            INT                NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetFieldValueMap_DataSetField FOREIGN KEY (DataSetFieldRowId) REFERENCES data.DataSetField(RowId)
        ,CONSTRAINT PK_DataSetFieldValueMap PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by DataSetFieldRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetFieldValueMap_DataSetFieldRowId
    ON data.DataSetFieldValueMap(DataSetFieldRowId);
GO

CREATE INDEX IX_DataSetFieldValueMap_Id ON data.DataSetFieldValueMap(Id);
GO

CREATE INDEX IX_DataSetFieldValueMap_IsCurrent ON data.DataSetFieldValueMap(IsCurrent);
GO

CREATE INDEX IX_DataSetFieldValueMap_IsDeleted ON data.DataSetFieldValueMap(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetFieldValueMap_Id_Current ON data.DataSetFieldValueMap(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetFieldValueMap_DataSetFieldId ON data.DataSetFieldValueMap(DataSetFieldId);
GO
