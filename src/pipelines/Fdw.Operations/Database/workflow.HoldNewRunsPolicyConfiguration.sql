-- The HoldNewRuns policy type (FDW-9493): refuses new runs. HoldKind is a HoldKinds option: WhileCriteriaHold refuses while the rule's criteria
-- hold, ForDuration for HoldMinutes after it fires, UntilReleased until a person releases it. Both are stated by whoever saves the policy; nothing is defaulted.
CREATE TABLE workflow.HoldNewRunsPolicyConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,PolicyRowId         INT                NOT NULL
        ,HoldKind            VARCHAR(20)       NOT NULL
        ,HoldMinutes         INT                NULL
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
        ,CONSTRAINT FK_HoldNewRunsPolicyConfiguration_Policy FOREIGN KEY (PolicyRowId) REFERENCES workflow.Policy(RowId)
        ,CONSTRAINT CK_HoldNewRunsPolicyConfiguration_HoldMinutes CHECK ((HoldKind = 'ForDuration' AND HoldMinutes IS NOT NULL AND HoldMinutes > 0) OR (HoldKind <> 'ForDuration' AND HoldMinutes IS NULL))
        ,CONSTRAINT PK_HoldNewRunsPolicyConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HoldNewRunsPolicyConfiguration_Id
    ON workflow.HoldNewRunsPolicyConfiguration(Id);
GO

CREATE INDEX IX_HoldNewRunsPolicyConfiguration_IsCurrent
    ON workflow.HoldNewRunsPolicyConfiguration(IsCurrent);
GO

CREATE INDEX IX_HoldNewRunsPolicyConfiguration_IsDeleted
    ON workflow.HoldNewRunsPolicyConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HoldNewRunsPolicyConfiguration_PolicyRowId_Current
    ON workflow.HoldNewRunsPolicyConfiguration(PolicyRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HoldNewRunsPolicyConfiguration_TenantId
    ON workflow.HoldNewRunsPolicyConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PolicyRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HoldNewRunsPolicyConfiguration_PolicyRowId
    ON workflow.HoldNewRunsPolicyConfiguration(PolicyRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The HoldNewRuns policy type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'HoldNewRunsPolicyConfiguration';
GO
