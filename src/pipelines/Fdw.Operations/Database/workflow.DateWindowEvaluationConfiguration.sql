-- The DateWindow evaluation type (FDW-9500): is the moment of what is judged inside a window, read in the stated time zone. A Fixed window (a DateWindowKinds
-- option) runs from StartsAt to EndsAt and states no times or days; a Recurring one runs on each of its days (workflow.DateWindowEvaluationDay) from FromTime to
-- ToTime, and a ToTime earlier than FromTime crosses midnight. The evaluation type refuses a window that is not well formed when an evaluation is saved.
CREATE TABLE workflow.DateWindowEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,WindowKind          VARCHAR(20)        NOT NULL
        ,StartsAt            DATETIMEOFFSET     NULL
        ,EndsAt              DATETIMEOFFSET     NULL
        ,FromTime            TIME               NULL
        ,ToTime              TIME               NULL
        ,TimeZone            VARCHAR(64)        NOT NULL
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
        ,CONSTRAINT FK_DateWindowEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_DateWindowEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DateWindowEvaluationConfiguration_Id
    ON workflow.DateWindowEvaluationConfiguration(Id);
GO

CREATE INDEX IX_DateWindowEvaluationConfiguration_IsCurrent
    ON workflow.DateWindowEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_DateWindowEvaluationConfiguration_IsDeleted
    ON workflow.DateWindowEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DateWindowEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.DateWindowEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DateWindowEvaluationConfiguration_TenantId
    ON workflow.DateWindowEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DateWindowEvaluationConfiguration_EvaluationRowId
    ON workflow.DateWindowEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DateWindow evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'DateWindowEvaluationConfiguration';
GO
