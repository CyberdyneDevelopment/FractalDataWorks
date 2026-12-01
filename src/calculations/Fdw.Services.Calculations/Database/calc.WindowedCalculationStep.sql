-- Why: a calculation's steps belong to its implementation, so each implementation owns its own
-- step table and holds them by its RowId (FDW-944).
CREATE TABLE calc.WindowedCalculationStep
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER    NOT NULL
        ,WindowedCalculationConfigurationRowId   INT    NOT NULL
        ,[Name]                   VARCHAR(200)       NOT NULL
        ,OperationType            VARCHAR(100)       NOT NULL
        ,Ordinal                  INT                 NOT NULL DEFAULT 0
        ,OutputAlias              VARCHAR(100)       NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                 NOT NULL DEFAULT 1
        ,IsDeleted                BIT                 NOT NULL DEFAULT 0
        ,CreateDate               DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_WindowedCalculationStep_WindowedCalculationConfiguration FOREIGN KEY (WindowedCalculationConfigurationRowId) REFERENCES calc.WindowedCalculationConfiguration(RowId)
        ,CONSTRAINT PK_WindowedCalculationStep PRIMARY KEY (RowId)
    );
GO

CREATE UNIQUE INDEX UX_WindowedCalculationStep_Id_Current
    ON calc.WindowedCalculationStep(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WindowedCalculationStep_Id
    ON calc.WindowedCalculationStep(Id);
GO

CREATE INDEX IX_WindowedCalculationStep_WindowedCalculationConfigurationRowId
    ON calc.WindowedCalculationStep(WindowedCalculationConfigurationRowId);
GO


CREATE INDEX IX_WindowedCalculationStep_IsCurrent
    ON calc.WindowedCalculationStep(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WindowedCalculationStep_TenantId
    ON calc.WindowedCalculationStep(TenantId);
GO
