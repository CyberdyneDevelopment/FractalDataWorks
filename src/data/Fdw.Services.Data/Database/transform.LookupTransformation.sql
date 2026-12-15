CREATE TABLE transform.LookupTransformation
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,TransformationId       UNIQUEIDENTIFIER   NOT NULL
        ,TransformationRowId    INT   NOT NULL
        ,LookupDataStoreName    VARCHAR(256)      NOT NULL DEFAULT ''
        ,LookupDataSetName      VARCHAR(256)      NOT NULL DEFAULT ''
        ,JoinKeys               VARCHAR(MAX)      NULL
        ,LookupColumns          VARCHAR(MAX)      NULL
        ,JoinType               VARCHAR(32)       NOT NULL DEFAULT 'Left'
        ,LookupColumnPrefix     VARCHAR(128)      NULL
        ,CacheLookupData        BIT                NOT NULL DEFAULT 1
        ,MaxCacheRows           INT                NOT NULL DEFAULT 0
        ,FailOnMissingLookup    BIT                NOT NULL DEFAULT 0
        ,CaseInsensitiveJoin    BIT                NOT NULL DEFAULT 0
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_LookupTransformation_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
        ,CONSTRAINT PK_LookupTransformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TransformationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_LookupTransformation_TransformationRowId
    ON transform.LookupTransformation(TransformationRowId);
GO

CREATE INDEX IX_LookupTransformation_IsCurrent
    ON transform.LookupTransformation(IsCurrent);
GO

CREATE INDEX IX_LookupTransformation_IsDeleted
    ON transform.LookupTransformation(IsDeleted);
GO

CREATE INDEX IX_LookupTransformation_TransformationId
    ON transform.LookupTransformation(TransformationId);
GO

CREATE UNIQUE INDEX UX_LookupTransformation_TransformationId_Current
    ON transform.LookupTransformation(TransformationId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_LookupTransformation_TenantId
    ON transform.LookupTransformation(TenantId);
GO
