-- The DataTestSuite domain (FDW-9687): Id, Name, Domain and Implementation, plus Owner, which a list of suites shows. It lives here and only
-- here: reading a suite stamps it onto its implementation, and saving one whose value differs writes a new version of this row. Everything else
-- a suite is lives on testing.DataTestSuiteConfiguration, reached through this row. A suite's name is unique among current rows in its tenant.
CREATE TABLE testing.DataTestSuite
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)       NOT NULL
        ,Domain              VARCHAR(100)       NOT NULL
        ,Implementation      VARCHAR(100)       NOT NULL
        ,Owner               VARCHAR(256)       NOT NULL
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
        ,CONSTRAINT PK_DataTestSuite PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataTestSuite_Id
    ON testing.DataTestSuite(Id);
GO

CREATE INDEX IX_DataTestSuite_IsCurrent
    ON testing.DataTestSuite(IsCurrent);
GO

CREATE INDEX IX_DataTestSuite_IsDeleted
    ON testing.DataTestSuite(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataTestSuite_Name_Tenant_Current
    ON testing.DataTestSuite([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataTestSuite_Name_Global_Current
    ON testing.DataTestSuite([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataTestSuite_Id_Current
    ON testing.DataTestSuite(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataTestSuite_TenantId
    ON testing.DataTestSuite(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The DataTestSuite domain -- names the implementation that holds each data test suite, and carries the fields a list of suites shows.',
    @level0type = N'SCHEMA', @level0name = N'testing',
    @level1type = N'TABLE',  @level1name = N'DataTestSuite';
GO
