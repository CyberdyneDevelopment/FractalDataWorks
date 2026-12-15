-- Why: a calculation's inputs belong to its implementation, so each implementation owns its own
-- input table and holds them by its RowId (FDW-944).
CREATE TABLE calc.WindowedCalculationInput
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationRowId   INT    NOT NULL
        ,InputAlias               VARCHAR(100)       NOT NULL
        ,InputKind                VARCHAR(50)        NOT NULL
        ,DataSetName              VARCHAR(200)       NULL
        ,ConnectionName           VARCHAR(200)       NULL
        ,ContainerPath            VARCHAR(500)       NULL
        ,ScalarValueTypeName      VARCHAR(50)        NULL
        ,ScalarValue              VARCHAR(MAX)       NULL
        ,Ordinal                  INT                 NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                 NOT NULL DEFAULT 1
        ,IsDeleted                BIT                 NOT NULL DEFAULT 0
        ,CreateDate               DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationInput_WindowedCalculationConfiguration FOREIGN KEY (WindowedCalculationConfigurationRowId) REFERENCES calc.WindowedCalculationConfiguration(RowId)
        ,CONSTRAINT PK_WindowedCalculationInput PRIMARY KEY (RowId)
    );
GO

CREATE UNIQUE INDEX UX_WindowedCalculationInput_Id_Current
    ON calc.WindowedCalculationInput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationInput_Id
    ON calc.WindowedCalculationInput(Id);
GO

CREATE INDEX IX_WindowedCalculationInput_WindowedCalculationConfigurationRowId
    ON calc.WindowedCalculationInput(WindowedCalculationConfigurationRowId);
GO


CREATE INDEX IX_WindowedCalculationInput_IsCurrent
    ON calc.WindowedCalculationInput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationInput_IsDeleted
    ON calc.WindowedCalculationInput(IsDeleted);
GO

CREATE INDEX IX_WindowedCalculationInput_TenantId
    ON calc.WindowedCalculationInput(TenantId);
GO
