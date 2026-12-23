CREATE TABLE pipe.Pipeline
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                      VARCHAR(200)      NOT NULL
        ,Domain                      VARCHAR(100)      NOT NULL
        ,Implementation              VARCHAR(100)      NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- The logical Id of the organization the pipeline belongs to (FDW-9999); NULL when it belongs to the tenant as a whole. It is stated when the pipeline is
        -- made and does not change after that (FDW-4573), so a pipeline still has one row under its Id (UX_Pipeline_Id).
        -- It holds no foreign key: an organization has versions, and its Id repeats across them (FDW-9990).
        ,OrganizationId      UNIQUEIDENTIFIER   NULL
        ,CONSTRAINT PK_Pipeline PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Pipeline_Id
    ON pipe.Pipeline(Id);
GO

CREATE INDEX IX_Pipeline_IsCurrent
    ON pipe.Pipeline(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Pipeline_IsDeleted
    ON pipe.Pipeline(IsDeleted);
GO

CREATE INDEX IX_Pipeline_Implementation
    ON pipe.Pipeline(Implementation);
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every
-- row, and citations (a {X}Id column on another table) hold a Foreign key to it.
CREATE UNIQUE INDEX UX_Pipeline_Id
    ON pipe.Pipeline(Id);
GO

CREATE UNIQUE INDEX UX_Pipeline_Name_Tenant_Current
    ON pipe.Pipeline([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Pipeline_Name_Global_Current
    ON pipe.Pipeline([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Pipeline_TenantId
    ON pipe.Pipeline(TenantId);
GO

-- FDW-9999: a list narrowed to one organization.
CREATE INDEX IX_Pipeline_OrganizationId
    ON pipe.Pipeline(OrganizationId);
GO
