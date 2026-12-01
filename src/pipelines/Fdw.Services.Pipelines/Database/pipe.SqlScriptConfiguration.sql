-- FDW-1442. The implementation row of a stored SQL script. Kind says what running it means: Query selects rows, NonQuery is a statement that changes data and answers how many rows it affected. DataStoreName is the data store it runs on, ScriptText the text with its values as named parameters (@Year), never spliced. Neither has a default: a script that does not say where it runs or what it does is refused. Description is here and not on pipe.Script because a changed description on the domain row would re-version it.
CREATE TABLE pipe.SqlScriptConfiguration
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,ScriptRowId                           INT                   NOT NULL
        ,DataStoreName                         VARCHAR(200)          NOT NULL
        ,Kind                                  VARCHAR(20)           NOT NULL
        ,ScriptText                            NVARCHAR(MAX)         NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_SqlScriptConfiguration_Script FOREIGN KEY (ScriptRowId) REFERENCES pipe.Script(RowId)
        ,CONSTRAINT CK_SqlScriptConfiguration_Kind CHECK (Kind IN ('Query', 'NonQuery'))
        ,CONSTRAINT PK_SqlScriptConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SqlScriptConfiguration_IsCurrent
    ON pipe.SqlScriptConfiguration(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SqlScriptConfiguration_IsDeleted
    ON pipe.SqlScriptConfiguration(IsDeleted);
GO

CREATE INDEX IX_SqlScriptConfiguration_ScriptRowId
    ON pipe.SqlScriptConfiguration(ScriptRowId);
GO

CREATE INDEX IX_SqlScriptConfiguration_TenantId
    ON pipe.SqlScriptConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The implementation row of a stored SQL script: its store, kind and text (FDW-1442).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'SqlScriptConfiguration';
GO
