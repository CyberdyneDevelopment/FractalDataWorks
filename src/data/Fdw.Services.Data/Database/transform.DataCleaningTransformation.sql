CREATE TABLE transform.DataCleaningTransformation
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,TransformationId         UNIQUEIDENTIFIER   NOT NULL
        ,TransformationRowId      INT   NOT NULL
        ,FieldRules               VARCHAR(MAX)      NULL
        ,EnableAutoDetect         BIT                NOT NULL DEFAULT 0
        ,DefaultStringCleaner     VARCHAR(128)      NULL
        ,DefaultNumericCleaner    VARCHAR(128)      NULL
        ,DefaultDateTimeCleaner   VARCHAR(128)      NULL
        ,FailOnFirstError         BIT                NOT NULL DEFAULT 1
        ,EnableLogging            BIT                NOT NULL DEFAULT 1
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataCleaningTransformation_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
        ,CONSTRAINT PK_DataCleaningTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TransformationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataCleaningTransformation_TransformationRowId
    ON transform.DataCleaningTransformation(TransformationRowId);
GO

CREATE INDEX IX_DataCleaningTransformation_IsCurrent
    ON transform.DataCleaningTransformation(IsCurrent);
GO

CREATE INDEX IX_DataCleaningTransformation_IsDeleted
    ON transform.DataCleaningTransformation(IsDeleted);
GO

CREATE INDEX IX_DataCleaningTransformation_TransformationId
    ON transform.DataCleaningTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_DataCleaningTransformation_TransformationId_Current
    ON transform.DataCleaningTransformation(TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DataCleaningTransformation_TenantId
    ON transform.DataCleaningTransformation(TenantId);
GO
