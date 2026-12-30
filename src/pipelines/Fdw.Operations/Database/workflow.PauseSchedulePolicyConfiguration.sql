-- The PauseSchedule policy type (FDW-9493): pauses the schedule. PauseKind is a PauseKinds option: UntilEnabled disables the schedule until a person
-- enables it; ForDuration skips its fires for PauseMinutes. Both are stated by whoever saves the policy; nothing is defaulted.
CREATE TABLE workflow.PauseSchedulePolicyConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,PolicyRowId         INT                NOT NULL
        ,PauseKind           VARCHAR(20)       NOT NULL
        ,PauseMinutes        INT                NULL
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
        ,CONSTRAINT FK_PauseSchedulePolicyConfiguration_Policy FOREIGN KEY (PolicyRowId) REFERENCES workflow.Policy(RowId)
        ,CONSTRAINT CK_PauseSchedulePolicyConfiguration_PauseMinutes CHECK ((PauseKind = 'ForDuration' AND PauseMinutes IS NOT NULL AND PauseMinutes > 0) OR (PauseKind <> 'ForDuration' AND PauseMinutes IS NULL))
        ,CONSTRAINT PK_PauseSchedulePolicyConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_PauseSchedulePolicyConfiguration_Id
    ON workflow.PauseSchedulePolicyConfiguration(Id);
GO

CREATE INDEX IX_PauseSchedulePolicyConfiguration_IsCurrent
    ON workflow.PauseSchedulePolicyConfiguration(IsCurrent);
GO

CREATE INDEX IX_PauseSchedulePolicyConfiguration_IsDeleted
    ON workflow.PauseSchedulePolicyConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_PauseSchedulePolicyConfiguration_PolicyRowId_Current
    ON workflow.PauseSchedulePolicyConfiguration(PolicyRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PauseSchedulePolicyConfiguration_TenantId
    ON workflow.PauseSchedulePolicyConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PolicyRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PauseSchedulePolicyConfiguration_PolicyRowId
    ON workflow.PauseSchedulePolicyConfiguration(PolicyRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The PauseSchedule policy type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'PauseSchedulePolicyConfiguration';
GO
