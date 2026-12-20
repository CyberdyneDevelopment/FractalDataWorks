-- The Note implementation: everything a Note carries. Reached only through its domain row --
-- NoteRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE workspace.NoteConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,NoteRowId            INT                NOT NULL
        ,SubjectType          VARCHAR(50)       NOT NULL
        ,SubjectId            UNIQUEIDENTIFIER   NOT NULL
        ,WorkspaceId          UNIQUEIDENTIFIER   NULL
        ,Body                 VARCHAR(MAX)      NOT NULL
        ,AuthorUserId         UNIQUEIDENTIFIER   NOT NULL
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
        -- The discussion columns (FDW-8978) come last, in the order FDW-8978.sql adds them to a table that exists, so a script and a publish leave the same table
        -- and a publish rebuilds nothing. NoteKind and IsAnswered are NOT NULL with no DEFAULT: the writer states them.
        ,NoteKind             VARCHAR(50)       NOT NULL
        ,ParentNoteId         UNIQUEIDENTIFIER   NULL
        ,IsAnswered           BIT                NOT NULL
        ,AnsweredByUserId     UNIQUEIDENTIFIER   NULL
        ,AnsweredAt           DATETIMEOFFSET     NULL
        ,CONSTRAINT FK_NoteConfiguration_Note FOREIGN KEY (NoteRowId) REFERENCES workspace.Note(RowId)
        ,CONSTRAINT FK_NoteConfiguration_Workspace FOREIGN KEY (WorkspaceId) REFERENCES workspace.Workspace(Id)
        ,CONSTRAINT PK_NoteConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_NoteConfiguration_Id
    ON workspace.NoteConfiguration(Id);
GO

CREATE INDEX IX_NoteConfiguration_IsCurrent
    ON workspace.NoteConfiguration(IsCurrent);
GO

CREATE INDEX IX_NoteConfiguration_IsDeleted
    ON workspace.NoteConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_NoteConfiguration_NoteRowId_Current
    ON workspace.NoteConfiguration(NoteRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_NoteConfiguration_SubjectType_SubjectId
    ON workspace.NoteConfiguration(SubjectType, SubjectId);
GO

CREATE INDEX IX_NoteConfiguration_WorkspaceId
    ON workspace.NoteConfiguration(WorkspaceId);
GO

CREATE INDEX IX_NoteConfiguration_AuthorUserId
    ON workspace.NoteConfiguration(AuthorUserId);
GO

CREATE INDEX IX_NoteConfiguration_ParentNoteId
    ON workspace.NoteConfiguration(ParentNoteId)
    WHERE ParentNoteId IS NOT NULL;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by NoteRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_NoteConfiguration_NoteRowId
    ON workspace.NoteConfiguration(NoteRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Note configuration.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'NoteConfiguration';
GO
