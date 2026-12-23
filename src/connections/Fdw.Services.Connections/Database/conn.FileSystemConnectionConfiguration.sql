CREATE TABLE conn.FileSystemConnectionConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ConnectionRowId     INT   NOT NULL
        ,Root                VARCHAR(1000)     NOT NULL
        ,SchemaDiscovery     VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT FK_FileSystemConnectionConfiguration_Connection FOREIGN KEY (ConnectionRowId) REFERENCES conn.[Connection](RowId)
        ,CONSTRAINT PK_FileSystemConnectionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_FileSystemConnectionConfiguration_IsCurrent
    ON conn.FileSystemConnectionConfiguration(IsCurrent);
GO

CREATE INDEX IX_FileSystemConnectionConfiguration_IsDeleted
    ON conn.FileSystemConnectionConfiguration(IsDeleted);
GO

CREATE INDEX IX_FileSystemConnectionConfiguration_TenantId
    ON conn.FileSystemConnectionConfiguration(TenantId);
GO

CREATE UNIQUE INDEX UX_FileSystemConnectionConfiguration_ConnectionRowId_Current
    ON conn.FileSystemConnectionConfiguration(ConnectionRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_FileSystemConnectionConfiguration_ConnectionRowId
    ON conn.FileSystemConnectionConfiguration(ConnectionRowId);
GO

-- Why: filtered on IsCurrent so version-on-write can retain the logical Id across versions —
-- an unfiltered UNIQUE(Id) makes the superseded row collide with its own replacement.
-- Why: unfiltered companion to UX_FileSystemConnectionConfiguration_Id_Current, mirroring conn.Connection's pair. The
-- filtered unique index covers only current rows, so point-in-time reads (GetAsOf) that look
-- up a logical Id across versions need this one.
