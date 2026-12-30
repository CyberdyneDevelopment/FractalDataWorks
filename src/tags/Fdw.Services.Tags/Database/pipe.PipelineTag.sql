-- A Pipeline carries a Tag (FDW-3669): one row per Pipeline and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a Pipeline retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- PipelineId holds a foreign key to the Pipeline domain row's Id, which is unique across every row (UX_Pipeline_Id).
CREATE TABLE pipe.PipelineTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,PipelineId         UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_PipelineTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_PipelineTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by PipelineId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineTag_PipelineId
    ON pipe.PipelineTag(PipelineId);
GO

CREATE UNIQUE INDEX UX_PipelineTag_Id_Current
    ON pipe.PipelineTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTag_IsCurrent
    ON pipe.PipelineTag(IsCurrent);
GO

CREATE INDEX IX_PipelineTag_IsDeleted
    ON pipe.PipelineTag(IsDeleted);
GO

CREATE INDEX IX_PipelineTag_TagId
    ON pipe.PipelineTag(TagId);
GO

CREATE INDEX IX_PipelineTag_TenantId
    ON pipe.PipelineTag(TenantId);
GO

-- Why: a Pipeline carries a tag at most once.
CREATE UNIQUE INDEX UX_PipelineTag_PipelineId_TagId_Current
    ON pipe.PipelineTag(PipelineId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineTag_Id
    ON pipe.PipelineTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a Pipeline carries: one row per Pipeline and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'pipe',
    @level1type = N'TABLE',  @level1name = N'PipelineTag';
GO
