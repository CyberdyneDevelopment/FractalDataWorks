-- The DataTestSuite implementation (FDW-9687): the suite's Gherkin text and the language its keywords are read in when the text states none.
-- FeatureText is NVARCHAR because Gherkin is written in any language. Reached only through its domain row -- DataTestSuiteRowId is the foreign
-- key to it. Language has no default: a suite states it.
CREATE TABLE testing.DataTestSuiteConfiguration
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataTestSuiteRowId  INT                NOT NULL
        ,FeatureText         NVARCHAR(MAX)      NOT NULL
        ,[Language]          VARCHAR(35)        NOT NULL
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
        ,CONSTRAINT FK_DataTestSuiteConfiguration_DataTestSuite FOREIGN KEY (DataTestSuiteRowId) REFERENCES testing.DataTestSuite(RowId)
        ,CONSTRAINT PK_DataTestSuiteConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataTestSuiteConfiguration_Id
    ON testing.DataTestSuiteConfiguration(Id);
GO

CREATE INDEX IX_DataTestSuiteConfiguration_IsCurrent
    ON testing.DataTestSuiteConfiguration(IsCurrent);
GO

CREATE INDEX IX_DataTestSuiteConfiguration_IsDeleted
    ON testing.DataTestSuiteConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataTestSuiteConfiguration_DataTestSuiteRowId_Current
    ON testing.DataTestSuiteConfiguration(DataTestSuiteRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataTestSuiteConfiguration_TenantId
    ON testing.DataTestSuiteConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataTestSuiteRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataTestSuiteConfiguration_DataTestSuiteRowId
    ON testing.DataTestSuiteConfiguration(DataTestSuiteRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The data test suite configuration.',
    @level0type = N'SCHEMA', @level0name = N'testing',
    @level1type = N'TABLE',  @level1name = N'DataTestSuiteConfiguration';
GO
