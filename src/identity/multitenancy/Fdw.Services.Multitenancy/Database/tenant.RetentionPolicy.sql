CREATE TABLE tenant.RetentionPolicy
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,OrganizationId     UNIQUEIDENTIFIER   NOT NULL
        ,DocumentType       VARCHAR(200)       NOT NULL
        ,PeriodYears        INT                NOT NULL DEFAULT 0
        ,PeriodMonths       INT                NOT NULL DEFAULT 0
        ,PeriodDays         INT                NOT NULL DEFAULT 0
        ,StartField         VARCHAR(200)       NOT NULL
        ,EndAction          VARCHAR(100)       NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_RetentionPolicy PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RetentionPolicy_Id
    ON tenant.RetentionPolicy(Id);
GO

CREATE INDEX IX_RetentionPolicy_TenantId
    ON tenant.RetentionPolicy(TenantId);
GO

CREATE UNIQUE INDEX UX_RetentionPolicy_OrganizationId_DocumentType_Current
    ON tenant.RetentionPolicy(OrganizationId, DocumentType)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_RetentionPolicy_IsCurrent
    ON tenant.RetentionPolicy(IsCurrent);
GO

CREATE INDEX IX_RetentionPolicy_IsDeleted
    ON tenant.RetentionPolicy(IsDeleted);
GO

-- Extended properties live beside the table so they deploy with it.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'How long an organization keeps documents of one type, which date the period counts from and what happens at the end. One current row per organization and document type.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The organization the policy applies to', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'OrganizationId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The document type the policy covers; its values belong to the application, not the platform', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'DocumentType';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The document field the period counts from, designated by an administrator (for example a signed date)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'StartField';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The name of the action the application performs on a document at the end of its period (for example Delete or Archive)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'EndAction';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The tenant the organization belongs to; it scopes who may read the row', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'TenantId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'RetentionPolicy', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
