CREATE TABLE sec.CredentialService
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_CredentialService PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_CredentialService_Id
    ON sec.CredentialService(Id);
GO

CREATE INDEX IX_CredentialService_IsCurrent
    ON sec.CredentialService(IsCurrent);
GO

CREATE INDEX IX_CredentialService_IsDeleted
    ON sec.CredentialService(IsDeleted);
GO

CREATE INDEX IX_CredentialService_Implementation
    ON sec.CredentialService(Implementation);
GO

CREATE UNIQUE INDEX UX_CredentialService_Id_Current
    ON sec.CredentialService(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_CredentialService_Name_Current
    ON sec.CredentialService([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_CredentialService_TenantId
    ON sec.CredentialService(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Credential service instances — a named indirection in front of a credential data vault. Consumers (Users, PAT, agent-key) resolve a credential service by name and execute vault commands through it. Parent header; type-specific policy lives on typed bodies.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via newsequentialid().',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Durable logical identity of this credential service. Stable across versions; minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Unique human-readable name for this credential service instance.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'Name';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Discriminator for the typed body. Matches the TypeOption name registered in the CredentialServiceTypes TypeCollection (e.g. Sql).',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'Implementation';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this credential service belongs to. NULL for global/system services.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this credential service. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version of this credential service record; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this credential service has been deleted and should not be visible to the application.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated from an external store.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'CredentialService',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
