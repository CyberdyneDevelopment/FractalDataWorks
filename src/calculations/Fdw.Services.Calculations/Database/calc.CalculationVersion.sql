-- The CalculationVersion domain: a version of a calculation held at a place (FDW-2560), as a glossary term version is (FDW-2331).
-- A calculation's own row, calc.CalculationEntity, is the version every caller of the tenant sees by its name, and a name finds exactly
-- one row, so another version of the same calculation cannot share it: it is its own row, here, pointing at the base calculation. The
-- place is an organization or a workspace (ScopeKind and ScopeId); a calculation has at most one version per place.
-- BaseCalculationId and ScopeId cite logical Ids with no foreign key, as every citation does: the domain row is re-versioned on write, so
-- the same Id is on the retired version and the current one. Name is the calculation's name joined to the place, so it is unique per place;
-- CalculationName is the plain name of the calculation the version belongs to.
-- A version's description, the calculation in the place's own words, is a row of catalog.Description under the description type CalculationVersion
-- (FDW-6208), not a column here: it is in the language of the caller's tenant, and the provider fills each page of versions.
CREATE TABLE calc.CalculationVersion
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(512)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,BaseCalculationId    UNIQUEIDENTIFIER   NOT NULL
        ,CalculationName      VARCHAR(200)      NOT NULL
        ,ScopeKind           VARCHAR(20)       NOT NULL
        ,ScopeId             UNIQUEIDENTIFIER   NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_CalculationVersion PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_CalculationVersion_Id
    ON calc.CalculationVersion(Id);
GO

CREATE INDEX IX_CalculationVersion_IsCurrent
    ON calc.CalculationVersion(IsCurrent);
GO

CREATE INDEX IX_CalculationVersion_IsDeleted
    ON calc.CalculationVersion(IsDeleted);
GO

CREATE UNIQUE INDEX UX_CalculationVersion_Id_Current
    ON calc.CalculationVersion(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_CalculationVersion_Name_Tenant_Current
    ON calc.CalculationVersion([Name], TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_CalculationVersion_Base_Scope_Tenant_Current
    ON calc.CalculationVersion(BaseCalculationId, ScopeKind, ScopeId, TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_CalculationVersion_BaseCalculationId
    ON calc.CalculationVersion(BaseCalculationId);
GO

CREATE INDEX IX_CalculationVersion_ScopeId
    ON calc.CalculationVersion(ScopeId);
GO

CREATE INDEX IX_CalculationVersion_TenantId
    ON calc.CalculationVersion(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A version of a calculation held at an organization or workspace.',
    @level0type = N'SCHEMA', @level0name = N'calc',
    @level1type = N'TABLE',  @level1name = N'CalculationVersion';
GO
