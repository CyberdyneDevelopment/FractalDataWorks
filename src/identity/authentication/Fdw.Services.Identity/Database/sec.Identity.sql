CREATE TABLE sec.[Identity]
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        -- Why: Id is the logical identity of this row, minted by the app via Guid.CreateVersion7()
        -- before INSERT. No DEFAULT — DB never generates this value.
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_Identity PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Identity_Id
    ON sec.[Identity](Id);
GO

CREATE INDEX IX_Identity_IsCurrent
    ON sec.[Identity](IsCurrent);
GO

CREATE INDEX IX_Identity_IsDeleted
    ON sec.[Identity](IsDeleted);
GO

CREATE INDEX IX_Identity_Name
    ON sec.[Identity]([Name]);
GO

CREATE INDEX IX_Identity_Implementation
    ON sec.[Identity](Implementation);
GO

CREATE UNIQUE INDEX UX_Identity_Id_Current
    ON sec.[Identity](Id)
    WHERE IsCurrent = 1;
GO

-- Why: a name is unique within a tenant, not across tenants: another tenant's identity is not visible to a caller (FDW-9266), so a name it holds is not a name taken.
CREATE UNIQUE INDEX UX_Identity_Name_Current
    ON sec.[Identity]([Name], TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
