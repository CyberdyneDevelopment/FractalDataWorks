CREATE TABLE transform.PivotTransformationPivotValue
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TransformationId        UNIQUEIDENTIFIER   NOT NULL
        ,PivotValue              VARCHAR(256)      NOT NULL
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
        ,CONSTRAINT PK_PivotTransformationPivotValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PivotTransformationPivotValue_TransformationId
    ON transform.PivotTransformationPivotValue(TransformationId);
GO

CREATE UNIQUE INDEX UX_PivotTransformationPivotValue_TransformationId_PivotValue_Current
    ON transform.PivotTransformationPivotValue(TransformationId, PivotValue)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PivotTransformationPivotValue_IsCurrent
    ON transform.PivotTransformationPivotValue(IsCurrent);
GO

CREATE INDEX IX_PivotTransformationPivotValue_IsDeleted
    ON transform.PivotTransformationPivotValue(IsDeleted);
GO

CREATE INDEX IX_PivotTransformationPivotValue_TenantId
    ON transform.PivotTransformationPivotValue(TenantId);
GO
