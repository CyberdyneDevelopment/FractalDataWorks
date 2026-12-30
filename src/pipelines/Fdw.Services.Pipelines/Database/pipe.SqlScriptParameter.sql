-- FDW-1442. A parameter a stored script declares: the named value its text takes (@Year). DataType is a DataTypes option name. IsRequired says whether a run must give it a value; there is no default value, because a value that stands for a choice is the caller's to give.
CREATE TABLE pipe.SqlScriptParameter
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,SqlScriptConfigurationRowId           INT                   NOT NULL
        ,Ordinal                               INT                   NOT NULL
        ,[Name]                                VARCHAR(128)          NOT NULL
        ,DataType                              VARCHAR(50)           NOT NULL
        ,IsRequired                            BIT                   NOT NULL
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
        ,CONSTRAINT FK_SqlScriptParameter_SqlScriptConfiguration FOREIGN KEY (SqlScriptConfigurationRowId) REFERENCES pipe.SqlScriptConfiguration(RowId)
        ,CONSTRAINT PK_SqlScriptParameter PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SqlScriptParameter_Id
    ON pipe.SqlScriptParameter(Id);
GO

CREATE INDEX IX_SqlScriptParameter_IsCurrent
    ON pipe.SqlScriptParameter(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SqlScriptParameter_IsDeleted
    ON pipe.SqlScriptParameter(IsDeleted);
GO

CREATE INDEX IX_SqlScriptParameter_SqlScriptConfigurationRowId
    ON pipe.SqlScriptParameter(SqlScriptConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_SqlScriptParameter_Id_Current
    ON pipe.SqlScriptParameter(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_SqlScriptParameter_SqlScriptConfigurationRowId_Name_Current
    ON pipe.SqlScriptParameter(SqlScriptConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_SqlScriptParameter_TenantId
    ON pipe.SqlScriptParameter(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A parameter a stored SQL script declares, with its type and whether a run must give it (FDW-1442).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'SqlScriptParameter';
GO
