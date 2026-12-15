CREATE TABLE transform.Transformation
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,Domain                   VARCHAR(100)       NOT NULL
        ,Implementation           VARCHAR(100)       NOT NULL
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        -- Why identity only (FDW-846): a domain row names a transformation and its implementation;
        -- what it does lives on the implementation (transform.FieldTransformationConfiguration).
        -- The old-engine payload (SecretManagerName, SecretKeyName, TransformationCategory) was read
        -- by nothing after that engine was deleted.
        ,CONSTRAINT PK_Transformation PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Transformation_Id
    ON transform.Transformation(Id);
GO

CREATE INDEX IX_Transformation_IsCurrent
    ON transform.Transformation(IsCurrent);
GO

CREATE INDEX IX_Transformation_IsDeleted
    ON transform.Transformation(IsDeleted);
GO

CREATE INDEX IX_Transformation_Name
    ON transform.Transformation([Name]);
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every
-- row, and citations (a {X}Id column on another table) hold a Foreign key to it.
CREATE UNIQUE INDEX UX_Transformation_Id
    ON transform.Transformation(Id);
GO

CREATE UNIQUE INDEX UX_Transformation_Name_Tenant_Current
    ON transform.Transformation([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Transformation_Name_Global_Current
    ON transform.Transformation([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Transformation_TenantId
    ON transform.Transformation(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A transformation defined once and attached to field mappings later (FDW-846). The domain row: identity only. The implementation says what it does.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'Transformation';
GO
