-- The Date evaluation type (FDW-9500): is the moment of what is judged before, on or after the stated moment, both read in the stated time zone and cut to the
-- stated granularity (a DateGranularities option: Instant, Minute, Hour or Day). It judges every subject; its rules hang from the domain row. The zone and the
-- granularity are checked by the evaluation type when an evaluation is saved, so their names are not repeated here.
CREATE TABLE workflow.DateEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
        ,Moment              DATETIMEOFFSET     NOT NULL
        ,TimeZone            VARCHAR(64)        NOT NULL
        ,Granularity         VARCHAR(20)        NOT NULL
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
        ,CONSTRAINT FK_DateEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_DateEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DateEvaluationConfiguration_Id
    ON workflow.DateEvaluationConfiguration(Id);
GO

CREATE INDEX IX_DateEvaluationConfiguration_IsCurrent
    ON workflow.DateEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_DateEvaluationConfiguration_IsDeleted
    ON workflow.DateEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DateEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.DateEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DateEvaluationConfiguration_TenantId
    ON workflow.DateEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DateEvaluationConfiguration_EvaluationRowId
    ON workflow.DateEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Date evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'DateEvaluationConfiguration';
GO
