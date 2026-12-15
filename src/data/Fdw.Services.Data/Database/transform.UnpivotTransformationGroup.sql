CREATE TABLE transform.UnpivotTransformationGroup
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TransformationId        UNIQUEIDENTIFIER   NOT NULL
        ,GroupKey                VARCHAR(128)      NOT NULL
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
        ,CONSTRAINT PK_UnpivotTransformationGroup PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UnpivotTransformationGroup_TransformationId
    ON transform.UnpivotTransformationGroup(TransformationId);
GO

CREATE UNIQUE INDEX UX_UnpivotTransformationGroup_TransformationId_GroupKey_Current
    ON transform.UnpivotTransformationGroup(TransformationId, GroupKey)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_UnpivotTransformationGroup_IsCurrent
    ON transform.UnpivotTransformationGroup(IsCurrent);
GO

CREATE INDEX IX_UnpivotTransformationGroup_IsDeleted
    ON transform.UnpivotTransformationGroup(IsDeleted);
GO

CREATE INDEX IX_UnpivotTransformationGroup_TenantId
    ON transform.UnpivotTransformationGroup(TenantId);
GO
