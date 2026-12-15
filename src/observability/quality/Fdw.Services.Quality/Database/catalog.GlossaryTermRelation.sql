CREATE TABLE catalog.GlossaryTermRelation
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,GlossaryTermConfigurationRowId   INT   NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,RelatedTermName     VARCHAR(200)      NOT NULL
        ,RelationType        VARCHAR(50)       NOT NULL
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
        ,CONSTRAINT FK_GlossaryTermRelation_GlossaryTermConfiguration FOREIGN KEY (GlossaryTermConfigurationRowId) REFERENCES catalog.GlossaryTermConfiguration(RowId)
        ,CONSTRAINT PK_GlossaryTermRelation PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GlossaryTermRelation_Id
    ON catalog.GlossaryTermRelation(Id);
GO

CREATE INDEX IX_GlossaryTermRelation_GlossaryTermId
    ON catalog.GlossaryTermRelation(GlossaryTermConfigurationRowId);
GO

CREATE INDEX IX_GlossaryTermRelation_IsCurrent
    ON catalog.GlossaryTermRelation(IsCurrent);
GO

CREATE INDEX IX_GlossaryTermRelation_IsDeleted
    ON catalog.GlossaryTermRelation(IsDeleted);
GO

CREATE INDEX IX_GlossaryTermRelation_RelationType
    ON catalog.GlossaryTermRelation(RelationType);
GO

CREATE INDEX IX_GlossaryTermRelation_TenantId
    ON catalog.GlossaryTermRelation(TenantId);
GO
