CREATE TABLE tenant.LegalHold
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,OrganizationId     UNIQUEIDENTIFIER   NOT NULL
        ,DocumentId         VARCHAR(400)       NOT NULL
        ,Reason             VARCHAR(1000)      NOT NULL
        ,PlacedBy           VARCHAR(128)       NOT NULL
        ,PlacedAt           DATETIMEOFFSET     NOT NULL
        ,LiftedBy           VARCHAR(128)       NULL
        ,LiftedAt           DATETIMEOFFSET     NULL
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
        ,CONSTRAINT PK_LegalHold PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_LegalHold_Id
    ON tenant.LegalHold(Id);
GO

CREATE INDEX IX_LegalHold_TenantId
    ON tenant.LegalHold(TenantId);
GO

CREATE UNIQUE INDEX UX_LegalHold_OrganizationId_DocumentId_Held
    ON tenant.LegalHold(OrganizationId, DocumentId)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND LiftedAt IS NULL;
GO

CREATE INDEX IX_LegalHold_IsCurrent
    ON tenant.LegalHold(IsCurrent);
GO

CREATE INDEX IX_LegalHold_IsDeleted
    ON tenant.LegalHold(IsDeleted);
GO

-- Extended properties live beside the table so they deploy with it.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A legal hold on one document of an organization. While LiftedAt is empty the retention job must not end the document. Lifting a hold keeps the row as the record of who held it and who released it.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The organization that holds the document', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'OrganizationId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The identifier the application gives the document; the platform does not interpret it', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'DocumentId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Why the document is held', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'Reason';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The user who placed the hold', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'PlacedBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The user who lifted the hold; empty while the hold stands', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'LiftedBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'When the hold was lifted; empty while the hold stands', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'LiftedAt';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The tenant the organization belongs to; it scopes who may read the row', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'TenantId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'LegalHold', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
