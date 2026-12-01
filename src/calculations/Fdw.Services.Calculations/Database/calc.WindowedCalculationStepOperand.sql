CREATE TABLE calc.WindowedCalculationStepOperand
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationStepRowId   INT    NOT NULL
        ,[Name]                 VARCHAR(200)       NOT NULL
        ,OperandType            VARCHAR(50)        NOT NULL
        ,InputAlias             VARCHAR(100)       NULL
        ,StepAlias              VARCHAR(100)       NULL
        ,FieldName              VARCHAR(200)       NULL
        ,LiteralValue           VARCHAR(MAX)       NULL
        ,Ordinal                INT                 NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                 NOT NULL DEFAULT 1
        ,IsDeleted              BIT                 NOT NULL DEFAULT 0
        ,CreateDate             DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationStepOperand_WindowedCalculationStep FOREIGN KEY (WindowedCalculationStepRowId) REFERENCES calc.WindowedCalculationStep(RowId)
        ,CONSTRAINT PK_WindowedCalculationStepOperand PRIMARY KEY (RowId)
    );
GO

CREATE UNIQUE INDEX UX_WindowedCalculationStepOperand_Id_Current
    ON calc.WindowedCalculationStepOperand(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationStepOperand_Id
    ON calc.WindowedCalculationStepOperand(Id);
GO

CREATE INDEX IX_WindowedCalculationStepOperand_WindowedCalculationStepRowId
    ON calc.WindowedCalculationStepOperand(WindowedCalculationStepRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationStepOperand_IsCurrent
    ON calc.WindowedCalculationStepOperand(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationStepOperand_TenantId
    ON calc.WindowedCalculationStepOperand(TenantId);
GO
