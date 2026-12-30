CREATE TABLE transform.CalculationTransformation
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,TransformationId          UNIQUEIDENTIFIER   NOT NULL
        ,TransformationRowId       INT   NOT NULL
        ,IncludeOriginalColumns    BIT                NOT NULL DEFAULT 1
        ,FailOnFirstError          BIT                NOT NULL DEFAULT 1
        ,FormulaLanguage           VARCHAR(100)      NOT NULL DEFAULT 'CSharp'
        ,EnableExpressionCaching   BIT                NOT NULL DEFAULT 1
        ,TenantId                  UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_CalculationTransformation_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
        ,CONSTRAINT PK_CalculationTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TransformationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_CalculationTransformation_TransformationRowId
    ON transform.CalculationTransformation(TransformationRowId);
GO

CREATE INDEX IX_CalculationTransformation_IsCurrent
    ON transform.CalculationTransformation(IsCurrent);
GO

CREATE INDEX IX_CalculationTransformation_IsDeleted
    ON transform.CalculationTransformation(IsDeleted);
GO

CREATE INDEX IX_CalculationTransformation_TransformationId
    ON transform.CalculationTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_CalculationTransformation_TransformationId_Current
    ON transform.CalculationTransformation(TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_CalculationTransformation_TenantId
    ON transform.CalculationTransformation(TenantId);
GO
