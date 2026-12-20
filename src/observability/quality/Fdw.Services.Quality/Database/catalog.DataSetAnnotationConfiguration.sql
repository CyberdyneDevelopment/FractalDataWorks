-- The DataSetAnnotation implementation: everything a DataSetAnnotation carries. Reached only through its domain row --
-- DataSetAnnotationRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE catalog.DataSetAnnotationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataSetAnnotationRowId  INT                NOT NULL
        ,DataSetName             VARCHAR(200)      NOT NULL
        ,BusinessOwner           VARCHAR(256)      NULL
        ,TechnicalOwner          VARCHAR(256)      NULL
        ,UpdateFrequency         VARCHAR(64)       NULL
        ,DataClassification      VARCHAR(64)       NULL
        ,IsResolved              BIT               NOT NULL DEFAULT 0
        ,ResolvedDate            DATETIMEOFFSET    NULL
        ,ResolvedBy              UNIQUEIDENTIFIER  NULL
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
        ,CONSTRAINT FK_DataSetAnnotationConfiguration_DataSetAnnotation FOREIGN KEY (DataSetAnnotationRowId) REFERENCES catalog.DataSetAnnotation(RowId)
        ,CONSTRAINT PK_DataSetAnnotationConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_DataSetAnnotationConfiguration_Resolved CHECK
            (
                (IsResolved = 1 AND ResolvedDate IS NOT NULL AND ResolvedBy IS NOT NULL)
                OR (IsResolved = 0 AND ResolvedDate IS NULL AND ResolvedBy IS NULL)
            )
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetAnnotationConfiguration_Id
    ON catalog.DataSetAnnotationConfiguration(Id);
GO

CREATE INDEX IX_DataSetAnnotationConfiguration_IsCurrent
    ON catalog.DataSetAnnotationConfiguration(IsCurrent);
GO

CREATE INDEX IX_DataSetAnnotationConfiguration_IsDeleted
    ON catalog.DataSetAnnotationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetAnnotationConfiguration_DataSetAnnotationRowId_Current
    ON catalog.DataSetAnnotationConfiguration(DataSetAnnotationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetAnnotationConfiguration_BusinessOwner
    ON catalog.DataSetAnnotationConfiguration(BusinessOwner);
GO

CREATE INDEX IX_DataSetAnnotationConfiguration_DataClassification
    ON catalog.DataSetAnnotationConfiguration(DataClassification);
GO

CREATE INDEX IX_DataSetAnnotationConfiguration_TenantId
    ON catalog.DataSetAnnotationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataSetAnnotationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetAnnotationConfiguration_DataSetAnnotationRowId
    ON catalog.DataSetAnnotationConfiguration(DataSetAnnotationRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DataSetAnnotation configuration.',
    @level0type = N'SCHEMA', @level0name = N'catalog',
    @level1type = N'TABLE',  @level1name = N'DataSetAnnotationConfiguration';
GO
