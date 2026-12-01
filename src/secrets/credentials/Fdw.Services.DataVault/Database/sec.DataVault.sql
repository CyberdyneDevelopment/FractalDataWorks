CREATE TABLE sec.DataVault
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
        ,CONSTRAINT PK_DataVault PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataVault_Id
    ON sec.DataVault(Id);
GO

CREATE INDEX IX_DataVault_IsCurrent
    ON sec.DataVault(IsCurrent);
GO

CREATE INDEX IX_DataVault_IsDeleted
    ON sec.DataVault(IsDeleted);
GO

CREATE INDEX IX_DataVault_Implementation
    ON sec.DataVault(Implementation);
GO

CREATE UNIQUE INDEX UX_DataVault_Id_Current
    ON sec.DataVault(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_DataVault_Name_Tenant_Current
    ON sec.DataVault([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataVault_Name_Global_Current
    ON sec.DataVault([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DataVault_TenantId
    ON sec.DataVault(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Data vault instances — restricted verify-only access to user-stored secrets (passwords, tokens, keys). Parent header; type-specific fields live on typed bodies.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via newsequentialid().',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Durable logical identity of this data vault. Stable across versions; minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Unique human-readable name for this data vault instance.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'Name';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Discriminator for the typed body. Matches the TypeOption name registered in the DataVaultTypes TypeCollection.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'Implementation';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this vault belongs to. NULL for global/system vaults.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this vault. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version of this vault record; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this vault has been deleted and should not be visible to the application.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated from an external store.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DataVault',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
