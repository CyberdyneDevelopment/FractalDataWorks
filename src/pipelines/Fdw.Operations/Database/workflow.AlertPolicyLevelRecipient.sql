-- Who an Alert policy level reaches (FDW-9493; workflow.EscalationLevelRecipient before 1.9).
CREATE TABLE workflow.AlertPolicyLevelRecipient
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,AlertPolicyLevelRowId  INT   NOT NULL
        ,Id                     UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                 VARCHAR(200)      NOT NULL
        ,Recipient              VARCHAR(500)      NOT NULL
        ,RecipientType          VARCHAR(50)       NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_AlertPolicyLevelRecipient_AlertPolicyLevel FOREIGN KEY (AlertPolicyLevelRowId) REFERENCES workflow.AlertPolicyLevel(RowId)
        ,CONSTRAINT PK_AlertPolicyLevelRecipient PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AlertPolicyLevelRecipient_Id
    ON workflow.AlertPolicyLevelRecipient(Id);
GO

CREATE INDEX IX_AlertPolicyLevelRecipient_AlertPolicyLevelRowId
    ON workflow.AlertPolicyLevelRecipient(AlertPolicyLevelRowId);
GO

CREATE INDEX IX_AlertPolicyLevelRecipient_IsCurrent
    ON workflow.AlertPolicyLevelRecipient(IsCurrent);
GO

CREATE INDEX IX_AlertPolicyLevelRecipient_IsDeleted
    ON workflow.AlertPolicyLevelRecipient(IsDeleted);
GO

CREATE INDEX IX_AlertPolicyLevelRecipient_RecipientType
    ON workflow.AlertPolicyLevelRecipient(RecipientType);
GO

CREATE INDEX IX_AlertPolicyLevelRecipient_TenantId
    ON workflow.AlertPolicyLevelRecipient(TenantId);
GO
