CREATE TABLE transform.PivotTransformation
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TransformationId        UNIQUEIDENTIFIER   NOT NULL
        ,TransformationRowId     INT   NOT NULL
        ,PivotColumn             VARCHAR(128)      NOT NULL DEFAULT ''
        ,ValueColumn             VARCHAR(128)      NOT NULL DEFAULT ''
        ,AggregationFunction     VARCHAR(32)       NOT NULL DEFAULT 'FIRST'
        ,PivotColumnPrefix       VARCHAR(128)      NULL
        ,DefaultValue            VARCHAR(256)      NULL
        ,FailOnFirstError        BIT                NOT NULL DEFAULT 1
        ,TenantId                UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId       UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PivotTransformation_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
        ,CONSTRAINT PK_PivotTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TransformationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_PivotTransformation_TransformationRowId
    ON transform.PivotTransformation(TransformationRowId);
GO

CREATE INDEX IX_PivotTransformation_IsCurrent
    ON transform.PivotTransformation(IsCurrent);
GO

CREATE INDEX IX_PivotTransformation_IsDeleted
    ON transform.PivotTransformation(IsDeleted);
GO

CREATE INDEX IX_PivotTransformation_TransformationId
    ON transform.PivotTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_PivotTransformation_TransformationId_Current
    ON transform.PivotTransformation(TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PivotTransformation_TenantId
    ON transform.PivotTransformation(TenantId);
GO
