CREATE TABLE transform.PivotTransformationRowIdentifier
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TransformationId        UNIQUEIDENTIFIER   NOT NULL
        ,ColumnName              VARCHAR(128)      NOT NULL
        ,Ordinal                 INT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT PK_PivotTransformationRowIdentifier PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PivotTransformationRowIdentifier_TransformationId
    ON transform.PivotTransformationRowIdentifier(TransformationId);
GO

CREATE UNIQUE INDEX UX_PivotTransformationRowIdentifier_TransformationId_ColumnName_Current
    ON transform.PivotTransformationRowIdentifier(TransformationId, ColumnName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PivotTransformationRowIdentifier_IsCurrent
    ON transform.PivotTransformationRowIdentifier(IsCurrent);
GO

CREATE INDEX IX_PivotTransformationRowIdentifier_IsDeleted
    ON transform.PivotTransformationRowIdentifier(IsDeleted);
GO

CREATE INDEX IX_PivotTransformationRowIdentifier_TenantId
    ON transform.PivotTransformationRowIdentifier(TenantId);
GO
