CREATE TABLE quality.QualityRuleReferenceValue
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,QualityRuleConfigurationRowId   INT   NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,[Value]            VARCHAR(MAX)      NOT NULL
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
        ,CONSTRAINT FK_QualityRuleReferenceValue_QualityRuleConfiguration FOREIGN KEY (QualityRuleConfigurationRowId) REFERENCES quality.QualityRuleConfiguration(RowId)
        ,CONSTRAINT PK_QualityRuleReferenceValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_QualityRuleReferenceValue_IsCurrent
    ON quality.QualityRuleReferenceValue(IsCurrent);
GO

CREATE INDEX IX_QualityRuleReferenceValue_IsDeleted
    ON quality.QualityRuleReferenceValue(IsDeleted);
GO

CREATE INDEX IX_QualityRuleReferenceValue_QualityRuleId
    ON quality.QualityRuleReferenceValue(QualityRuleConfigurationRowId);
GO

CREATE INDEX IX_QualityRuleReferenceValue_TenantId
    ON quality.QualityRuleReferenceValue(TenantId);
GO
