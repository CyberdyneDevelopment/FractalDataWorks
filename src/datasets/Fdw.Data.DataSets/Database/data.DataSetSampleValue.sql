-- Why nullable Value: a sample may deliberately leave a cell empty, and that is different from the
-- cell not being part of the sample. Resolution order when a sketched set is queried is samples
-- first, then the generator for anything a sample does not cover, then null — never invention.
CREATE TABLE data.DataSetSampleValue
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)      NOT NULL
        ,DataSetSampleRowId    UNIQUEIDENTIFIER   NOT NULL
        ,DataSetFieldId        UNIQUEIDENTIFIER   NOT NULL
        ,[Value]               VARCHAR(MAX)      NULL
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
        ,CONSTRAINT PK_DataSetSampleValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetSampleValue_Id ON data.DataSetSampleValue(Id);
GO

CREATE INDEX IX_DataSetSampleValue_IsCurrent ON data.DataSetSampleValue(IsCurrent);
GO

CREATE INDEX IX_DataSetSampleValue_IsDeleted ON data.DataSetSampleValue(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetSampleValue_Id_Current ON data.DataSetSampleValue(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetSampleValue_DataSetSampleRowId ON data.DataSetSampleValue(DataSetSampleRowId);
GO
