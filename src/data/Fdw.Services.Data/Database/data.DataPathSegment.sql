CREATE TABLE data.DataPathSegment
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,DataPathId         UNIQUEIDENTIFIER   NOT NULL
        ,DataPathRowId      INT   NOT NULL
        ,SegmentValue       VARCHAR(200)      NOT NULL
        ,Ordinal            INT                NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataPathSegment_DataPath FOREIGN KEY (DataPathRowId) REFERENCES data.DataPath(RowId)
        ,CONSTRAINT PK_DataPathSegment PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by DataPathRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataPathSegment_DataPathRowId
    ON data.DataPathSegment(DataPathRowId);
GO

CREATE INDEX IX_DataPathSegment_DataPathId
    ON data.DataPathSegment(DataPathId);
GO

CREATE INDEX IX_DataPathSegment_Id
    ON data.DataPathSegment(Id);
GO

CREATE INDEX IX_DataPathSegment_IsCurrent
    ON data.DataPathSegment(IsCurrent);
GO

CREATE INDEX IX_DataPathSegment_IsDeleted
    ON data.DataPathSegment(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataPathSegment_DataPathId_Ordinal_Current
    ON data.DataPathSegment(DataPathId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataPathSegment_Id_Current
    ON data.DataPathSegment(Id)
    WHERE IsCurrent = 1;
GO
