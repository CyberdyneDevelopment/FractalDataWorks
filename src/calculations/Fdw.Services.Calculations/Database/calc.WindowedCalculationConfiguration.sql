-- Why: Added RowId for version-on-write pattern. Id was previously PK which broke soft-delete versioning.
CREATE TABLE calc.WindowedCalculationConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        -- Why: physical FK to calc.CalculationEntity(RowId).
        -- The keystone ComposeTypedBody loads this typed body by JOINing child->parent on the
        -- physical RowId FK and filtering by the parent's logical Id; without it Windowed could
        -- not be composed via the base typed-provider dictionary like every other typed body.
        ,CalculationEntityRowId INT  NOT NULL
        ,TargetField           VARCHAR(200)      NOT NULL
        ,WindowFunction        VARCHAR(100)      NOT NULL
        ,CalculationSource     VARCHAR(100)       NOT NULL
        ,OutputDataSetName     VARCHAR(200)       NULL
        ,ResultFieldName       VARCHAR(200)       NOT NULL
        ,ResultDataTypeName    VARCHAR(50)        NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationConfiguration_CalculationEntity FOREIGN KEY (CalculationEntityRowId) REFERENCES calc.CalculationEntity(RowId)
        ,CONSTRAINT PK_WindowedCalculationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by CalculationEntityRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_WindowedCalculationConfiguration_CalculationEntityRowId
    ON calc.WindowedCalculationConfiguration(CalculationEntityRowId);
GO

CREATE INDEX IX_WindowedCalculationConfiguration_Id
    ON calc.WindowedCalculationConfiguration(Id);
GO

CREATE INDEX IX_WindowedCalculationConfiguration_IsCurrent
    ON calc.WindowedCalculationConfiguration(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationConfiguration_IsDeleted
    ON calc.WindowedCalculationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WindowedCalculationConfiguration_Id_Current
    ON calc.WindowedCalculationConfiguration(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationConfiguration_TenantId
    ON calc.WindowedCalculationConfiguration(TenantId);
GO
