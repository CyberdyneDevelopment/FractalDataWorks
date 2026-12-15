-- Why: Relational replacement for WindowedCalculationStep.GroupByFields/OrderByFields (formerly
-- VARCHAR(MAX) comma-delimited name lists). Fields are referenced by DataSetField Id,
-- not by name, so that lineage + rename + RBAC all compose correctly.
CREATE TABLE calc.WindowedCalculationStepField
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationStepRowId     INT    NOT NULL
        ,DataSetFieldId        UNIQUEIDENTIFIER   NOT NULL
        ,StepFieldRole            VARCHAR(20)        NOT NULL
        ,Ordinal                  INT                 NOT NULL DEFAULT 0
        ,Direction                VARCHAR(10)        NULL
        ,TenantId                 UNIQUEIDENTIFIER    NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER    NULL
        ,IsCurrent                BIT                 NOT NULL DEFAULT 1
        ,IsDeleted                BIT                 NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET      NULL
        ,CreateDate               DATETIMEOFFSET      NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET      NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationStepField_WindowedCalculationStep FOREIGN KEY (WindowedCalculationStepRowId) REFERENCES calc.WindowedCalculationStep(RowId)
        ,CONSTRAINT PK_WindowedCalculationStepField PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_WindowedCalculationStepField_Role CHECK (StepFieldRole IN ('GroupBy', 'OrderBy'))
        ,CONSTRAINT CK_WindowedCalculationStepField_Direction CHECK (Direction IS NULL OR Direction IN ('Asc', 'Desc'))
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_WindowedCalculationStepField_Id
    ON calc.WindowedCalculationStepField(Id);
GO

CREATE INDEX IX_WindowedCalculationStepField_WindowedCalculationStepRowId
    ON calc.WindowedCalculationStepField(WindowedCalculationStepRowId);
GO

CREATE INDEX IX_WindowedCalculationStepField_DataSetFieldId
    ON calc.WindowedCalculationStepField(DataSetFieldId);
GO

CREATE INDEX IX_WindowedCalculationStepField_StepFieldRole
    ON calc.WindowedCalculationStepField(StepFieldRole);
GO

CREATE INDEX IX_WindowedCalculationStepField_IsCurrent
    ON calc.WindowedCalculationStepField(IsCurrent);
GO

CREATE INDEX IX_WindowedCalculationStepField_IsDeleted
    ON calc.WindowedCalculationStepField(IsDeleted);
GO

CREATE INDEX IX_WindowedCalculationStepField_TenantId
    ON calc.WindowedCalculationStepField(TenantId);
GO
