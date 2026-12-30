CREATE TABLE calc.WindowedCalculationOrderField
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationId       UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationRowId    INT    NOT NULL
        ,DataSetFieldId           UNIQUEIDENTIFIER   NOT NULL
        ,Direction                   VARCHAR(10)        NOT NULL DEFAULT 'Asc'
        ,Ordinal                     INT                 NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                 NOT NULL DEFAULT 1
        ,IsDeleted               BIT                 NOT NULL DEFAULT 0
        ,CreateDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationOrderField_WindowedCalculationConfiguration FOREIGN KEY (WindowedCalculationConfigurationRowId) REFERENCES calc.WindowedCalculationConfiguration(RowId)
        ,CONSTRAINT PK_WindowedCalculationOrderField PRIMARY KEY (RowId)
        ,CONSTRAINT CK_WindowedCalculationOrderField_Direction CHECK (Direction IN ('Asc', 'Desc'))
    );
GO

-- FDW-9487: the configuration providers read this table by WindowedCalculationConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_WindowedCalculationOrderField_WindowedCalculationConfigurationRowId
    ON calc.WindowedCalculationOrderField(WindowedCalculationConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_WindowedCalculationOrderField_Id_Current
    ON calc.WindowedCalculationOrderField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationOrderField_Id
    ON calc.WindowedCalculationOrderField(Id);
GO

CREATE INDEX IX_WindowedCalculationOrderField_WindowedCalcId
    ON calc.WindowedCalculationOrderField(WindowedCalculationConfigurationId);
GO

CREATE INDEX IX_WindowedCalculationOrderField_IsCurrent
    ON calc.WindowedCalculationOrderField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationOrderField_IsDeleted
    ON calc.WindowedCalculationOrderField(IsDeleted);
GO

CREATE INDEX IX_WindowedCalculationOrderField_TenantId
    ON calc.WindowedCalculationOrderField(TenantId);
GO
