-- The Note domain: Id, Name, Domain and Implementation. Everything a Note is lives on
-- workspace.NoteConfiguration, reached through this row.
CREATE TABLE workspace.Note
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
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
        ,CONSTRAINT PK_Note PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Note_Id
    ON workspace.Note(Id);
GO

CREATE INDEX IX_Note_IsCurrent
    ON workspace.Note(IsCurrent);
GO

CREATE INDEX IX_Note_IsDeleted
    ON workspace.Note(IsDeleted);
GO

CREATE INDEX IX_Note_Name
    ON workspace.Note([Name]);
GO

CREATE UNIQUE INDEX UX_Note_Id_Current
    ON workspace.Note(Id)
    WHERE IsCurrent = 1;
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Note domain -- names the implementation that holds each Note.',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'Note';
GO
