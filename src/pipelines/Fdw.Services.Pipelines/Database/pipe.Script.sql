-- FDW-1442 (stored scripts). The Script domain: the name of each stored SQL script and the implementation that holds it. It is written once and never re-versioned, so Id is unique across every row and a citation of it holds a foreign key; what changes (the text, the store, the description) lives on the implementation row, which is versioned on its own. A script is for ETL, and only a DataEngineer may write or run one.
CREATE TABLE pipe.Script
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,[Name]                                VARCHAR(200)          NOT NULL
        ,Domain                                VARCHAR(100)          NOT NULL
        ,Implementation                        VARCHAR(100)          NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Script PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Script_Id
    ON pipe.Script(Id);
GO

CREATE INDEX IX_Script_IsCurrent
    ON pipe.Script(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Script_IsDeleted
    ON pipe.Script(IsDeleted);
GO

CREATE INDEX IX_Script_Implementation
    ON pipe.Script(Implementation);
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every row, and a citation holds a foreign key to it.
CREATE UNIQUE INDEX UX_Script_Id
    ON pipe.Script(Id);
GO

CREATE UNIQUE INDEX UX_Script_Name_Tenant_Current
    ON pipe.Script([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Script_Name_Global_Current
    ON pipe.Script([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Script_TenantId
    ON pipe.Script(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The Script domain: names each stored SQL script and the implementation that holds it (FDW-1442).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'Script';
GO
