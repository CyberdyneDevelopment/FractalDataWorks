-- The CalculationEntity domain: Id, Name, Domain and Implementation, plus the field a list of calculation
-- entities shows (IsEnabled), so a list reads this table alone. It lives here and only here:
-- reading a calculation stamps them onto its implementation, and saving one whose values differ writes a new
-- version of this row from them (FDW-978, FDW-1006). Everything else a calculation is lives on its per-kind
-- implementation table (calc.WindowedCalculationConfiguration). A calculation's description is a row of catalog.Description under the
-- description type Calculation (FDW-6208), not a column here: it is in the language of the caller's tenant, and the provider fills each page.
CREATE TABLE calc.CalculationEntity
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER    NOT NULL
        ,[Name]                  VARCHAR(200)       NOT NULL
        ,Domain   VARCHAR(100)      NOT NULL
        ,Implementation   VARCHAR(100)      NOT NULL
        ,IsEnabled               BIT                 NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                 NOT NULL DEFAULT 1
        ,IsDeleted               BIT                 NOT NULL DEFAULT 0
        ,CreateDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_CalculationEntity PRIMARY KEY (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Name under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_CalculationEntity_Name
    ON calc.CalculationEntity(Name);
GO

-- Why current-only: the domain row is re-versioned when a field its list shows changes (FDW-1006), so the
-- same Id is on the retired version and the current one. Nothing cites this row's Id with a Foreign key (every
-- other table hangs from its RowId), so no unfiltered unique index is needed for one.
CREATE UNIQUE INDEX UX_CalculationEntity_Id_Current
    ON calc.CalculationEntity(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_CalculationEntity_Id
    ON calc.CalculationEntity(Id);
GO

CREATE INDEX IX_CalculationEntity_IsCurrent
    ON calc.CalculationEntity(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_CalculationEntity_IsDeleted
    ON calc.CalculationEntity(IsDeleted);
GO

CREATE INDEX IX_CalculationEntity_TenantId
    ON calc.CalculationEntity(TenantId);
GO

