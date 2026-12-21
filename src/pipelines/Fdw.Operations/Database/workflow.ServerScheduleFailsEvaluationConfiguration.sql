-- The ServerScheduleFails evaluation type (FDW-9494): how many fires in a row of any one schedule of the tenant failed to start a run. Attached at the
-- tenant's Server. It carries what every evaluation states and nothing of its own; its rules hang from the domain row.
CREATE TABLE workflow.ServerScheduleFailsEvaluationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRowId     INT                NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,FiresOnEntry        BIT                NOT NULL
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
        ,CONSTRAINT FK_ServerScheduleFailsEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_ServerScheduleFailsEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ServerScheduleFailsEvaluationConfiguration_Id
    ON workflow.ServerScheduleFailsEvaluationConfiguration(Id);
GO

CREATE INDEX IX_ServerScheduleFailsEvaluationConfiguration_IsCurrent
    ON workflow.ServerScheduleFailsEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_ServerScheduleFailsEvaluationConfiguration_IsDeleted
    ON workflow.ServerScheduleFailsEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ServerScheduleFailsEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.ServerScheduleFailsEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ServerScheduleFailsEvaluationConfiguration_TenantId
    ON workflow.ServerScheduleFailsEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ServerScheduleFailsEvaluationConfiguration_EvaluationRowId
    ON workflow.ServerScheduleFailsEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ServerScheduleFails evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'ServerScheduleFailsEvaluationConfiguration';
GO
