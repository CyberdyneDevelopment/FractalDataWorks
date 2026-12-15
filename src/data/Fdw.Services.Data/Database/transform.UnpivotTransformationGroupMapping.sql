CREATE TABLE transform.UnpivotTransformationGroupMapping
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TransformationId        UNIQUEIDENTIFIER   NOT NULL
        ,GroupKey                VARCHAR(128)      NOT NULL
        ,SourceColumnName        VARCHAR(128)      NOT NULL
        ,OutputColumnName        VARCHAR(128)      NOT NULL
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
        ,CONSTRAINT PK_UnpivotTransformationGroupMapping PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UnpivotTransformationGroupMapping_TransformationId
    ON transform.UnpivotTransformationGroupMapping(TransformationId);
GO

CREATE INDEX IX_UnpivotTransformationGroupMapping_TransformationId_GroupKey
    ON transform.UnpivotTransformationGroupMapping(TransformationId, GroupKey);
GO

CREATE UNIQUE INDEX UX_UnpivotTransformationGroupMapping_Natural_Current
    ON transform.UnpivotTransformationGroupMapping(TransformationId, GroupKey, SourceColumnName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_UnpivotTransformationGroupMapping_IsCurrent
    ON transform.UnpivotTransformationGroupMapping(IsCurrent);
GO

CREATE INDEX IX_UnpivotTransformationGroupMapping_IsDeleted
    ON transform.UnpivotTransformationGroupMapping(IsDeleted);
GO

CREATE INDEX IX_UnpivotTransformationGroupMapping_TenantId
    ON transform.UnpivotTransformationGroupMapping(TenantId);
GO
