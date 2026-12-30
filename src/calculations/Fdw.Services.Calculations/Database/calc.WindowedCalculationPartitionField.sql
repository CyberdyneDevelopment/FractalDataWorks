CREATE TABLE calc.WindowedCalculationPartitionField
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationId       UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationRowId    INT    NOT NULL
        ,DataSetFieldId           UNIQUEIDENTIFIER   NOT NULL
        ,Ordinal                     INT                 NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                 NOT NULL DEFAULT 1
        ,IsDeleted               BIT                 NOT NULL DEFAULT 0
        ,CreateDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationPartitionField_WindowedCalculationConfiguration FOREIGN KEY (WindowedCalculationConfigurationRowId) REFERENCES calc.WindowedCalculationConfiguration(RowId)
        ,CONSTRAINT PK_WindowedCalculationPartitionField PRIMARY KEY (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by WindowedCalculationConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_WindowedCalculationPartitionField_WindowedCalculationConfigurationRowId
    ON calc.WindowedCalculationPartitionField(WindowedCalculationConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_WindowedCalculationPartitionField_Id_Current
    ON calc.WindowedCalculationPartitionField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationPartitionField_Id
    ON calc.WindowedCalculationPartitionField(Id);
GO

CREATE INDEX IX_WindowedCalculationPartitionField_WindowedCalcId
    ON calc.WindowedCalculationPartitionField(WindowedCalculationConfigurationId);
GO

CREATE INDEX IX_WindowedCalculationPartitionField_IsCurrent
    ON calc.WindowedCalculationPartitionField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationPartitionField_IsDeleted
    ON calc.WindowedCalculationPartitionField(IsDeleted);
GO

CREATE INDEX IX_WindowedCalculationPartitionField_TenantId
    ON calc.WindowedCalculationPartitionField(TenantId);
GO
