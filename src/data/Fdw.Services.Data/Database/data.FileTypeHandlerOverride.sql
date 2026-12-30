CREATE TABLE data.FileTypeHandlerOverride
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataPathRowId       INT   NOT NULL
        ,Extension           VARCHAR(20)       NOT NULL
        ,HandlerName         VARCHAR(200)      NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_FileTypeHandlerOverride_DataPath FOREIGN KEY (DataPathRowId) REFERENCES data.DataPath(RowId)
        ,CONSTRAINT PK_FileTypeHandlerOverride PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_FileTypeHandlerOverride_Id
    ON data.FileTypeHandlerOverride(Id);
GO

CREATE UNIQUE INDEX UX_FileTypeHandlerOverride_PathExtension
    ON data.FileTypeHandlerOverride(DataPathRowId, Extension)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_FileTypeHandlerOverride_DataPathRowId
    ON data.FileTypeHandlerOverride(DataPathRowId);
GO

CREATE INDEX IX_FileTypeHandlerOverride_IsCurrent
    ON data.FileTypeHandlerOverride(IsCurrent);
GO

CREATE INDEX IX_FileTypeHandlerOverride_IsDeleted
    ON data.FileTypeHandlerOverride(IsDeleted);
GO
