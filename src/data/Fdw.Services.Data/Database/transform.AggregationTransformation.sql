CREATE TABLE transform.AggregationTransformation
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,TransformationId      UNIQUEIDENTIFIER   NOT NULL
        ,TransformationRowId   INT   NOT NULL
        ,IncludeRowCount       BIT                NOT NULL DEFAULT 0
        ,SortByGroupKey        BIT                NOT NULL DEFAULT 1
        ,FailOnFirstError      BIT                NOT NULL DEFAULT 1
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
        ,CONSTRAINT FK_AggregationTransformation_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
        ,CONSTRAINT PK_AggregationTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TransformationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_AggregationTransformation_TransformationRowId
    ON transform.AggregationTransformation(TransformationRowId);
GO

CREATE INDEX IX_AggregationTransformation_IsCurrent
    ON transform.AggregationTransformation(IsCurrent);
GO

CREATE INDEX IX_AggregationTransformation_IsDeleted
    ON transform.AggregationTransformation(IsDeleted);
GO

CREATE INDEX IX_AggregationTransformation_TransformationId
    ON transform.AggregationTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_AggregationTransformation_TransformationId_Current
    ON transform.AggregationTransformation(TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_AggregationTransformation_TenantId
    ON transform.AggregationTransformation(TenantId);
GO
