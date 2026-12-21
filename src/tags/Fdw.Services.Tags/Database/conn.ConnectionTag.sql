-- A Connection carries a Tag (FDW-3669): one row per Connection and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a Connection retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- ConnectionId cites the Connection domain row's Id with no foreign key: the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current, FDW-8397).
CREATE TABLE conn.ConnectionTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,ConnectionId       UNIQUEIDENTIFIER   NOT NULL
        ,TagId               UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_ConnectionTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_ConnectionTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
        -- ConnectionId cites the Connection domain row's Id with no foreign key (FDW-8397): the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current). Linking a tag asks the citation check (ConnectionTaggableKind).
    );
GO

CREATE UNIQUE INDEX UX_ConnectionTag_Id_Current
    ON conn.ConnectionTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ConnectionTag_IsCurrent
    ON conn.ConnectionTag(IsCurrent);
GO

CREATE INDEX IX_ConnectionTag_IsDeleted
    ON conn.ConnectionTag(IsDeleted);
GO

CREATE INDEX IX_ConnectionTag_TagId
    ON conn.ConnectionTag(TagId);
GO

CREATE INDEX IX_ConnectionTag_TenantId
    ON conn.ConnectionTag(TenantId);
GO

-- Why: a Connection carries a tag at most once.
CREATE UNIQUE INDEX UX_ConnectionTag_ConnectionId_TagId_Current
    ON conn.ConnectionTag(ConnectionId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConnectionTag_Id
    ON conn.ConnectionTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a Connection carries: one row per Connection and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'conn',
    @level1type = N'TABLE',  @level1name = N'ConnectionTag';
GO
