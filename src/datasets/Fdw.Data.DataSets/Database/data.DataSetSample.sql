-- Why samples exist alongside generators: a generator answers "make me 5,000 plausible customers".
-- It does not answer "here are the six rows I actually mean", which is what people use to argue
-- about a model. Several per data set, so "happy path" and "the awkward edges" both live.
-- DataSetId cites the DataSet domain row's Id with no foreign key: the row is versioned on write, so its Id repeats across versions. The API checks
-- the data set exists before a sample is written.
CREATE TABLE data.DataSetSample
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetId       UNIQUEIDENTIFIER                NOT NULL
        ,IsDefault          BIT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT PK_DataSetSample PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetSample_Id ON data.DataSetSample(Id);
GO

CREATE INDEX IX_DataSetSample_IsCurrent ON data.DataSetSample(IsCurrent);
GO

CREATE INDEX IX_DataSetSample_IsDeleted ON data.DataSetSample(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetSample_Id_Current ON data.DataSetSample(Id) WHERE IsCurrent = 1;
GO

