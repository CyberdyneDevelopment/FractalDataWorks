-- A Schedule carries a Tag (FDW-3669): one row per Schedule and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a Schedule retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- ScheduleId holds a foreign key to the Schedule domain row's Id, which is unique across every row (UX_Schedule_Id).
CREATE TABLE sched.ScheduleTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,ScheduleId         UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_ScheduleTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_ScheduleTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by ScheduleId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ScheduleTag_ScheduleId
    ON sched.ScheduleTag(ScheduleId);
GO

CREATE UNIQUE INDEX UX_ScheduleTag_Id_Current
    ON sched.ScheduleTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ScheduleTag_IsCurrent
    ON sched.ScheduleTag(IsCurrent);
GO

CREATE INDEX IX_ScheduleTag_IsDeleted
    ON sched.ScheduleTag(IsDeleted);
GO

CREATE INDEX IX_ScheduleTag_TagId
    ON sched.ScheduleTag(TagId);
GO

CREATE INDEX IX_ScheduleTag_TenantId
    ON sched.ScheduleTag(TenantId);
GO

-- Why: a Schedule carries a tag at most once.
CREATE UNIQUE INDEX UX_ScheduleTag_ScheduleId_TagId_Current
    ON sched.ScheduleTag(ScheduleId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ScheduleTag_Id
    ON sched.ScheduleTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a Schedule carries: one row per Schedule and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'sched',
    @level1type = N'TABLE',  @level1name = N'ScheduleTag';
GO
