-- Why a row table rather than values alone: the interesting placeholder rows are the ones where the
-- COMBINATION across fields is the point, so a row has to be addressable as a row.
CREATE TABLE data.DataSetSampleRow
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetSampleId    UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_DataSetSampleRow PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetSampleRow_Id ON data.DataSetSampleRow(Id);
GO

CREATE INDEX IX_DataSetSampleRow_IsCurrent ON data.DataSetSampleRow(IsCurrent);
GO

CREATE INDEX IX_DataSetSampleRow_IsDeleted ON data.DataSetSampleRow(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetSampleRow_Id_Current ON data.DataSetSampleRow(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetSampleRow_DataSetSampleId ON data.DataSetSampleRow(DataSetSampleId);
GO
