-- FDW-1581. The ConnectionAssignment implementation: the organization, the purpose, the grant it uses (the grant's logical Id) and an
-- optional base folder inside the grant's folder. Reached only through its domain row.
-- FDW-3396. SupersededAt: when a later assignment for the same organization and purpose replaced this one, or it was unassigned. A
-- superseded assignment takes no new files but still reads the files stored under it; NULL while it is the one in force.
CREATE TABLE tenant.ConnectionAssignmentConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,ConnectionAssignmentRowId INT                NOT NULL
        ,OrganizationId        UNIQUEIDENTIFIER   NOT NULL
        ,Purpose               VARCHAR(100)      NOT NULL
        ,GrantId               UNIQUEIDENTIFIER   NOT NULL
        ,BaseFolder            VARCHAR(500)       NULL
        ,SupersededAt          DATETIMEOFFSET     NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ConnectionAssignmentConfiguration_ConnectionAssignment FOREIGN KEY (ConnectionAssignmentRowId) REFERENCES tenant.ConnectionAssignment(RowId)
        ,CONSTRAINT PK_ConnectionAssignmentConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ConnectionAssignmentConfiguration_IsCurrent
    ON tenant.ConnectionAssignmentConfiguration(IsCurrent);
GO

CREATE INDEX IX_ConnectionAssignmentConfiguration_IsDeleted
    ON tenant.ConnectionAssignmentConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ConnectionAssignmentConfiguration_ConnectionAssignmentRowId_Current
    ON tenant.ConnectionAssignmentConfiguration(ConnectionAssignmentRowId)
    WHERE IsCurrent = 1;
GO

-- Why: an organization has one assignment in force per purpose; the ones it superseded stay, so stored files keep resolving (FDW-3396).
CREATE UNIQUE INDEX UX_ConnectionAssignmentConfiguration_Organization_Purpose_Current
    ON tenant.ConnectionAssignmentConfiguration(OrganizationId, Purpose)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND SupersededAt IS NULL;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionAssignmentRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConnectionAssignmentConfiguration_ConnectionAssignmentRowId
    ON tenant.ConnectionAssignmentConfiguration(ConnectionAssignmentRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ConnectionAssignment configuration.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'ConnectionAssignmentConfiguration';
GO
