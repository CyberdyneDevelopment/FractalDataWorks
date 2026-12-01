-- The QualityRule implementation: everything a QualityRule carries. Reached only through its domain row --
-- QualityRuleRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE quality.QualityRuleConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,QualityRuleRowId  INT                NOT NULL
        ,DataSetName       VARCHAR(200)      NOT NULL
        ,FieldName         VARCHAR(200)      NULL
        ,RuleType          VARCHAR(64)       NOT NULL
        ,Severity          VARCHAR(32)       NOT NULL
        ,IsEnabled         BIT                NOT NULL
        ,MinValue          VARCHAR(256)      NULL
        ,MaxValue          VARCHAR(256)      NULL
        ,Pattern           VARCHAR(1000)     NULL
        ,Expression        VARCHAR(MAX)      NULL
        ,AutoRemediate     BIT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT FK_QualityRuleConfiguration_QualityRule FOREIGN KEY (QualityRuleRowId) REFERENCES quality.QualityRule(RowId)
        ,CONSTRAINT PK_QualityRuleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_QualityRuleConfiguration_IsCurrent
    ON quality.QualityRuleConfiguration(IsCurrent);
GO

CREATE INDEX IX_QualityRuleConfiguration_IsDeleted
    ON quality.QualityRuleConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_QualityRuleConfiguration_QualityRuleRowId_Current
    ON quality.QualityRuleConfiguration(QualityRuleRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_QualityRuleConfiguration_DataSetName
    ON quality.QualityRuleConfiguration(DataSetName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_QualityRuleConfiguration_RuleType
    ON quality.QualityRuleConfiguration(RuleType);
GO

CREATE INDEX IX_QualityRuleConfiguration_Severity
    ON quality.QualityRuleConfiguration(Severity);
GO

CREATE INDEX IX_QualityRuleConfiguration_TenantId
    ON quality.QualityRuleConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The QualityRule configuration.',
    @level0type = N'SCHEMA', @level0name = N'quality',
    @level1type = N'TABLE',  @level1name = N'QualityRuleConfiguration';
GO
