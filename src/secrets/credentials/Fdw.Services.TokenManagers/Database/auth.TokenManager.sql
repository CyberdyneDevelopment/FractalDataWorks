CREATE TABLE auth.TokenManager
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,[Name]               VARCHAR(256)      NOT NULL
        ,Domain               VARCHAR(100)      NOT NULL
        ,Implementation       VARCHAR(100)      NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_TokenManager PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TokenManager_Id
    ON auth.TokenManager(Id);
GO

CREATE INDEX IX_TokenManager_IsCurrent
    ON auth.TokenManager(IsCurrent);
GO

CREATE INDEX IX_TokenManager_IsDeleted
    ON auth.TokenManager(IsDeleted);
GO

CREATE INDEX IX_TokenManager_Name
    ON auth.TokenManager([Name]);
GO

CREATE UNIQUE INDEX UX_TokenManager_Id_Current
    ON auth.TokenManager(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_TokenManager_Name_Current
    ON auth.TokenManager([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
