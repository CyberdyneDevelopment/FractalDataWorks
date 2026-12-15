CREATE TABLE catalog.GlossaryTermLinkedDataSet
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,GlossaryTermConfigurationRowId   INT   NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,DataSetName         VARCHAR(200)      NOT NULL
        ,FieldName           VARCHAR(200)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GlossaryTermLinkedDataSet_GlossaryTermConfiguration FOREIGN KEY (GlossaryTermConfigurationRowId) REFERENCES catalog.GlossaryTermConfiguration(RowId)
        ,CONSTRAINT PK_GlossaryTermLinkedDataSet PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GlossaryTermLinkedDataSet_Id
    ON catalog.GlossaryTermLinkedDataSet(Id);
GO

CREATE INDEX IX_GlossaryTermLinkedDataSet_DataSetName
    ON catalog.GlossaryTermLinkedDataSet(DataSetName);
GO

CREATE INDEX IX_GlossaryTermLinkedDataSet_GlossaryTermId
    ON catalog.GlossaryTermLinkedDataSet(GlossaryTermConfigurationRowId);
GO

CREATE INDEX IX_GlossaryTermLinkedDataSet_IsCurrent
    ON catalog.GlossaryTermLinkedDataSet(IsCurrent);
GO

CREATE INDEX IX_GlossaryTermLinkedDataSet_IsDeleted
    ON catalog.GlossaryTermLinkedDataSet(IsDeleted);
GO

CREATE INDEX IX_GlossaryTermLinkedDataSet_TenantId
    ON catalog.GlossaryTermLinkedDataSet(TenantId);
GO
