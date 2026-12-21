CREATE TABLE catalog.DataSetAnnotationFieldDescription
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,DataSetAnnotationConfigurationRowId   INT   NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                   VARCHAR(200)      NOT NULL
        ,FieldName                VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT FK_DataSetAnnotationFieldDescription_DataSetAnnotationConfiguration FOREIGN KEY (DataSetAnnotationConfigurationRowId) REFERENCES catalog.DataSetAnnotationConfiguration(RowId)
        ,CONSTRAINT PK_DataSetAnnotationFieldDescription PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetAnnotationFieldDescription_DataSetAnnotationId
    ON catalog.DataSetAnnotationFieldDescription(DataSetAnnotationConfigurationRowId);
GO

CREATE INDEX IX_DataSetAnnotationFieldDescription_IsCurrent
    ON catalog.DataSetAnnotationFieldDescription(IsCurrent);
GO

CREATE INDEX IX_DataSetAnnotationFieldDescription_IsDeleted
    ON catalog.DataSetAnnotationFieldDescription(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetAnnotationFieldDescription_Id_Current
    ON catalog.DataSetAnnotationFieldDescription(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetAnnotationFieldDescription_TenantId
    ON catalog.DataSetAnnotationFieldDescription(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetAnnotationFieldDescription_Id
    ON catalog.DataSetAnnotationFieldDescription(Id);
GO
