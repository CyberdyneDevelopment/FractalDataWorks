-- A day of the week a Recurring DateWindow evaluation (FDW-9500) is open on: the name of a WeekDays option, Monday to Sunday. A Recurring window states at least
-- one; a Fixed window states none. The evaluation type checks both when an evaluation is saved, so the names are not repeated here.
CREATE TABLE workflow.DateWindowEvaluationDay
    (
         RowId                                    INT IDENTITY(1,1) NOT NULL
        ,Id                                       UNIQUEIDENTIFIER   NOT NULL
        ,DateWindowEvaluationConfigurationRowId  INT                NOT NULL
        ,Day                                      VARCHAR(10)        NOT NULL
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
        ,CONSTRAINT FK_DateWindowEvaluationDay_DateWindowEvaluationConfiguration FOREIGN KEY (DateWindowEvaluationConfigurationRowId) REFERENCES workflow.DateWindowEvaluationConfiguration(RowId)
        ,CONSTRAINT PK_DateWindowEvaluationDay PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DateWindowEvaluationDay_Id
    ON workflow.DateWindowEvaluationDay(Id);
GO

CREATE INDEX IX_DateWindowEvaluationDay_DateWindowEvaluationConfigurationRowId
    ON workflow.DateWindowEvaluationDay(DateWindowEvaluationConfigurationRowId);
GO

CREATE INDEX IX_DateWindowEvaluationDay_IsCurrent
    ON workflow.DateWindowEvaluationDay(IsCurrent);
GO

CREATE INDEX IX_DateWindowEvaluationDay_IsDeleted
    ON workflow.DateWindowEvaluationDay(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DateWindowEvaluationDay_Configuration_Day_Current
    ON workflow.DateWindowEvaluationDay(DateWindowEvaluationConfigurationRowId, Day)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DateWindowEvaluationDay_TenantId
    ON workflow.DateWindowEvaluationDay(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A day of the week a recurring DateWindow evaluation is open on.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'DateWindowEvaluationDay';
GO
