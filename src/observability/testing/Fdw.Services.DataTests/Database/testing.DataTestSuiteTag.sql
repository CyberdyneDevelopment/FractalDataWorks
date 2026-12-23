-- A tag of a data test suite (FDW-9687), as its author states it. A suite may have none.
CREATE TABLE testing.DataTestSuiteTag
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,DataTestSuiteConfigurationRowId  INT   NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              NVARCHAR(200)      NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataTestSuiteTag_DataTestSuiteConfiguration FOREIGN KEY (DataTestSuiteConfigurationRowId) REFERENCES testing.DataTestSuiteConfiguration(RowId)
        ,CONSTRAINT PK_DataTestSuiteTag PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek; without an index a close can seek on, the write fails.
CREATE INDEX IX_DataTestSuiteTag_Id
    ON testing.DataTestSuiteTag(Id);
GO

CREATE INDEX IX_DataTestSuiteTag_DataTestSuiteConfigurationRowId
    ON testing.DataTestSuiteTag(DataTestSuiteConfigurationRowId);
GO

CREATE INDEX IX_DataTestSuiteTag_IsCurrent
    ON testing.DataTestSuiteTag(IsCurrent);
GO

CREATE INDEX IX_DataTestSuiteTag_IsDeleted
    ON testing.DataTestSuiteTag(IsDeleted);
GO

CREATE INDEX IX_DataTestSuiteTag_TenantId
    ON testing.DataTestSuiteTag(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags of a data test suite.',
    @level0type = N'SCHEMA', @level0name = N'testing',
    @level1type = N'TABLE',  @level1name = N'DataTestSuiteTag';
GO
