CREATE TABLE catalog.DataSetAnnotationFieldBusinessName
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,DataSetAnnotationConfigurationRowId   INT   NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                   VARCHAR(200)      NOT NULL
        ,FieldName                VARCHAR(200)      NOT NULL
        ,BusinessName             VARCHAR(200)      NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetAnnotationFieldBusinessName_DataSetAnnotationConfiguration FOREIGN KEY (DataSetAnnotationConfigurationRowId) REFERENCES catalog.DataSetAnnotationConfiguration(RowId)
        ,CONSTRAINT PK_DataSetAnnotationFieldBusinessName PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetAnnotationFieldBusinessName_DataSetAnnotationId
    ON catalog.DataSetAnnotationFieldBusinessName(DataSetAnnotationConfigurationRowId);
GO

CREATE INDEX IX_DataSetAnnotationFieldBusinessName_IsCurrent
    ON catalog.DataSetAnnotationFieldBusinessName(IsCurrent);
GO

CREATE INDEX IX_DataSetAnnotationFieldBusinessName_IsDeleted
    ON catalog.DataSetAnnotationFieldBusinessName(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetAnnotationFieldBusinessName_Id_Current
    ON catalog.DataSetAnnotationFieldBusinessName(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetAnnotationFieldBusinessName_TenantId
    ON catalog.DataSetAnnotationFieldBusinessName(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetAnnotationFieldBusinessName_Id
    ON catalog.DataSetAnnotationFieldBusinessName(Id);
GO
