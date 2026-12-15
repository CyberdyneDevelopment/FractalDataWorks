CREATE TABLE sec.SecretManager
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,Environment         VARCHAR(50)       NULL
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
        ,CONSTRAINT PK_SecretManager PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SecretManager_Id
    ON sec.SecretManager(Id);
GO

CREATE INDEX IX_SecretManager_IsCurrent
    ON sec.SecretManager(IsCurrent);
GO

CREATE INDEX IX_SecretManager_IsDeleted
    ON sec.SecretManager(IsDeleted);
GO

CREATE INDEX IX_SecretManager_Name
    ON sec.SecretManager([Name]);
GO

CREATE INDEX IX_SecretManager_Implementation
    ON sec.SecretManager(Implementation);
GO

CREATE UNIQUE INDEX UX_SecretManager_Id_Current
    ON sec.SecretManager(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_SecretManager_Name_Current
    ON sec.SecretManager([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
