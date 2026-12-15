-- The discussion on a field out of a Graph data set (FDW-5294): the questions asked about a field and the replies, in order. An abstract data
-- set is defined by people who have not yet decided where each field's value comes from, so the open questions travel with the field
-- (the Fields board of the designer: "Is this the day's average, or its high and low as two fields?").
-- A cascade child of data.GraphDataSetField, as data.GraphDataSetComponentFieldTransformation is of data.GraphDataSetComponentField: it is
-- carried on the field and re-saved with it. Who wrote a note, and when, are its audit columns (CreateOnBehalfOf, CreateDate).
-- The state of a field (Intended, Defined, Question open) is NOT stored: it is worked out from the field, the data set's intended sources
-- and these notes (GraphFieldStates), so it cannot disagree with them. A field has a question open while it has a Question note that is
-- not answered.
-- NoteKind is the name of a GraphFieldNoteKinds option (Question, Reply); the list is a TypeCollection, so no CHECK names it. The one CHECK
-- binds only the kind it names: a Reply is never marked answered, only a Question is.
CREATE TABLE data.GraphDataSetFieldNote
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetFieldRowId      INT                NOT NULL
        ,NoteKind                    VARCHAR(50)       NOT NULL
        ,Body                        VARCHAR(MAX)      NOT NULL
        ,Ordinal                     INT                NOT NULL
        -- No default (FDW-1102): whoever writes a note says whether it is answered; a new question says no.
        ,IsAnswered                  BIT                NOT NULL
        ,TenantId                    UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Who wrote the note and when (FDW-5452). The audit columns hold the SQL login, and a child row is inserted fresh on every save of the data set, so the author and the
        -- time are their own columns and are carried across saves. Null only for a note written before authors were recorded; the server sets both on every new note.
        -- These four columns come last so that an existing database, which takes them with ALTER TABLE ADD, has the columns in the order this file declares.
        ,AuthorUserId                UNIQUEIDENTIFIER   NULL
        ,AuthoredAt                  DATETIMEOFFSET     NULL
        -- Who answered the note and when; null until it is answered. A note answered before this was recorded has IsAnswered set and neither.
        ,AnsweredByUserId            UNIQUEIDENTIFIER   NULL
        ,AnsweredAt                  DATETIMEOFFSET     NULL
        ,CONSTRAINT FK_GraphDataSetFieldNote_GraphDataSetField FOREIGN KEY (GraphDataSetFieldRowId) REFERENCES data.GraphDataSetField(RowId)
        ,CONSTRAINT CK_GraphDataSetFieldNote_Reply CHECK (NoteKind <> 'Reply' OR IsAnswered = 0)
        ,CONSTRAINT CK_GraphDataSetFieldNote_Author CHECK ((AuthorUserId IS NULL AND AuthoredAt IS NULL) OR (AuthorUserId IS NOT NULL AND AuthoredAt IS NOT NULL))
        ,CONSTRAINT CK_GraphDataSetFieldNote_Answered CHECK ((AnsweredByUserId IS NULL AND AnsweredAt IS NULL) OR (IsAnswered = 1 AND AnsweredByUserId IS NOT NULL AND AnsweredAt IS NOT NULL))
        ,CONSTRAINT PK_GraphDataSetFieldNote PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetFieldNote_Id
    ON data.GraphDataSetFieldNote(Id);
GO

CREATE INDEX IX_GraphDataSetFieldNote_GraphDataSetFieldRowId
    ON data.GraphDataSetFieldNote(GraphDataSetFieldRowId);
GO

CREATE INDEX IX_GraphDataSetFieldNote_IsCurrent
    ON data.GraphDataSetFieldNote(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetFieldNote_IsDeleted
    ON data.GraphDataSetFieldNote(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetFieldNote_Id_Current
    ON data.GraphDataSetFieldNote(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- A field's notes are in one order.
CREATE UNIQUE INDEX UX_GraphDataSetFieldNote_Field_Ordinal_Current
    ON data.GraphDataSetFieldNote(GraphDataSetFieldRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The discussion on a field out of a Graph data set: questions and replies, in order (FDW-5294).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetFieldNote';
GO
