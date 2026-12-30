-- The HomePage implementation: everything a HomePage carries. Reached only through its domain row --
-- HomePageRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE settings.HomePageConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,HomePageRowId  INT                NOT NULL
        ,ScopeKind           VARCHAR(20)       NOT NULL
        ,ScopeId             UNIQUEIDENTIFIER   NOT NULL
        ,State               VARCHAR(20)       NOT NULL
        ,Body                VARCHAR(MAX)      NOT NULL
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
        ,CONSTRAINT FK_HomePageConfiguration_HomePage FOREIGN KEY (HomePageRowId) REFERENCES settings.HomePage(RowId)
        ,CONSTRAINT PK_HomePageConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HomePageConfiguration_Id
    ON settings.HomePageConfiguration(Id);
GO

CREATE INDEX IX_HomePageConfiguration_IsCurrent
    ON settings.HomePageConfiguration(IsCurrent);
GO

CREATE INDEX IX_HomePageConfiguration_IsDeleted
    ON settings.HomePageConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HomePageConfiguration_HomePageRowId_Current
    ON settings.HomePageConfiguration(HomePageRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HomePageConfiguration_TenantId
    ON settings.HomePageConfiguration(TenantId);
GO

CREATE INDEX IX_HomePageConfiguration_ScopeId
    ON settings.HomePageConfiguration(ScopeId);
GO

CREATE UNIQUE INDEX UX_HomePageConfiguration_ScopeKind_ScopeId_State_Current
    ON settings.HomePageConfiguration(ScopeKind, ScopeId, State)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by HomePageRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HomePageConfiguration_HomePageRowId
    ON settings.HomePageConfiguration(HomePageRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The HomePage configuration.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'HomePageConfiguration';
GO
