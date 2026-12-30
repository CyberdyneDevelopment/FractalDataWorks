-- A case of a data test suite (FDW-9687): one scenario of its feature text, or one Examples row of an outline, in the order the text gives
-- them. Cases are made from the text when the suite saves and are never written apart. Rows of one outline share a Name.
CREATE TABLE testing.DataTestCase
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,DataTestSuiteConfigurationRowId  INT   NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              NVARCHAR(500)      NOT NULL
        ,Ordinal             INT                NOT NULL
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
        ,CONSTRAINT FK_DataTestCase_DataTestSuiteConfiguration FOREIGN KEY (DataTestSuiteConfigurationRowId) REFERENCES testing.DataTestSuiteConfiguration(RowId)
        ,CONSTRAINT PK_DataTestCase PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek; without an index a close can seek on, the write fails.
CREATE INDEX IX_DataTestCase_Id
    ON testing.DataTestCase(Id);
GO

CREATE INDEX IX_DataTestCase_DataTestSuiteConfigurationRowId
    ON testing.DataTestCase(DataTestSuiteConfigurationRowId);
GO

CREATE INDEX IX_DataTestCase_IsCurrent
    ON testing.DataTestCase(IsCurrent);
GO

CREATE INDEX IX_DataTestCase_IsDeleted
    ON testing.DataTestCase(IsDeleted);
GO

CREATE INDEX IX_DataTestCase_TenantId
    ON testing.DataTestCase(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The cases of a data test suite, made from its feature text.',
    @level0type = N'SCHEMA', @level0name = N'testing',
    @level1type = N'TABLE',  @level1name = N'DataTestCase';
GO
