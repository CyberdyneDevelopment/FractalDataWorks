-- The ComponentIo evaluation type (FDW-9496): what a pipeline component took in, passed on, rejected, how long it took and the code it failed with, judged when it
-- finishes. It takes the place of the 1.8.0 type of the same name and attaches at a component. It carries what every evaluation states and nothing of its own; its rules
-- hang from the domain row.
CREATE TABLE workflow.ComponentIoEvaluationConfiguration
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
        ,CONSTRAINT FK_ComponentIoEvaluationConfiguration_Evaluation FOREIGN KEY (EvaluationRowId) REFERENCES workflow.Evaluation(RowId)
        ,CONSTRAINT PK_ComponentIoEvaluationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ComponentIoEvaluationConfiguration_Id
    ON workflow.ComponentIoEvaluationConfiguration(Id);
GO

CREATE INDEX IX_ComponentIoEvaluationConfiguration_IsCurrent
    ON workflow.ComponentIoEvaluationConfiguration(IsCurrent);
GO

CREATE INDEX IX_ComponentIoEvaluationConfiguration_IsDeleted
    ON workflow.ComponentIoEvaluationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ComponentIoEvaluationConfiguration_EvaluationRowId_Current
    ON workflow.ComponentIoEvaluationConfiguration(EvaluationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ComponentIoEvaluationConfiguration_TenantId
    ON workflow.ComponentIoEvaluationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by EvaluationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ComponentIoEvaluationConfiguration_EvaluationRowId
    ON workflow.ComponentIoEvaluationConfiguration(EvaluationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ComponentIo evaluation type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'ComponentIoEvaluationConfiguration';
GO
