-- The disabled state of a Connection (FDW-3951): one logical row per Connection, versioned on write. A Connection is disabled when its current row has no EnabledAt.
-- Disabling inserts a row; enabling saves a new version of the same row carrying EnabledAt and EnabledReason; disabling again saves another, so the history of both stays.
-- The state is kept apart from the Connection's definition (conn.Connection is identity only, FDW-805): an evaluation firing on the ETL host writes here without saving
-- the connection, so it cannot race a person's edit, and an ordinary save of the connection cannot write a stale state back.
-- ConnectionId cites the Connection domain row's Id with no foreign key: the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current, FDW-8397).
-- TenantId is the Connection's own tenant, stamped by the writer: a writer signed in as the system has no tenant in session, and the column default would put the row where the Connection's tenant cannot see it.
CREATE TABLE conn.ConnectionDisabled
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,ConnectionId        UNIQUEIDENTIFIER   NOT NULL
        ,DisabledAt          DATETIMEOFFSET     NOT NULL
        ,DisabledReason      VARCHAR(2000)      NOT NULL
        ,DisabledBy          VARCHAR(400)       NOT NULL
        ,EnabledAt           DATETIMEOFFSET     NULL
        ,EnabledReason       VARCHAR(2000)      NULL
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
        ,CONSTRAINT PK_ConnectionDisabled PRIMARY KEY CLUSTERED (RowId)
        -- ConnectionId cites the Connection domain row's Id with no foreign key (FDW-8397): the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current). A disable reads the connection first and refuses one that is not current (ConnectionDisabledStates).
        -- Why: a Connection is enabled again with the reason, and not otherwise: both columns are set or both are NULL.
        ,CONSTRAINT CK_ConnectionDisabled_Enabled CHECK ((EnabledAt IS NULL AND EnabledReason IS NULL) OR (EnabledAt IS NOT NULL AND EnabledReason IS NOT NULL))
    );
GO

CREATE UNIQUE INDEX UX_ConnectionDisabled_Id_Current
    ON conn.ConnectionDisabled(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ConnectionDisabled_IsCurrent
    ON conn.ConnectionDisabled(IsCurrent);
GO

CREATE INDEX IX_ConnectionDisabled_IsDeleted
    ON conn.ConnectionDisabled(IsDeleted);
GO

CREATE INDEX IX_ConnectionDisabled_TenantId
    ON conn.ConnectionDisabled(TenantId);
GO

-- Why: a Connection has at most one current state row, and it is read by ConnectionId on every connection resolution.
CREATE UNIQUE INDEX UX_ConnectionDisabled_ConnectionId_Current
    ON conn.ConnectionDisabled(ConnectionId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConnectionDisabled_Id
    ON conn.ConnectionDisabled(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The disabled state of a Connection, one logical row per Connection, versioned on write: disabled while the current row has no EnabledAt.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'When the Connection was disabled.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled',
    @level2type = N'COLUMN', @level2name = N'DisabledAt';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Why it was disabled: the sentence of the evaluation rule that fired, or what a person wrote.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled',
    @level2type = N'COLUMN', @level2name = N'DisabledReason';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Who or what disabled it: the evaluation and rule that fired, or the person.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled',
    @level2type = N'COLUMN', @level2name = N'DisabledBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'When a person enabled the Connection again. NULL while it is disabled.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled',
    @level2type = N'COLUMN', @level2name = N'EnabledAt';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Why it was enabled again. NULL while it is disabled.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionDisabled',
    @level2type = N'COLUMN', @level2name = N'EnabledReason';
GO
