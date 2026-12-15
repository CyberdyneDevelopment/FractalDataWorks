-- The Policy domain (FDW-9493): Id, Name, Domain and Implementation. A policy is what an evaluation's rule does when it fires; Implementation is the name of a
-- PolicyTypes option, and everything the policy carries lives on that type's own table (workflow.<Type>PolicyConfiguration), reached through this row.
CREATE TABLE workflow.Policy
    (
         RowId               INT IDENTITY(1,1) NOT NULL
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
        ,CONSTRAINT PK_Policy PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Policy_Id
    ON workflow.Policy(Id);
GO

CREATE INDEX IX_Policy_IsCurrent
    ON workflow.Policy(IsCurrent);
GO

CREATE INDEX IX_Policy_IsDeleted
    ON workflow.Policy(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Policy_Name_Tenant_Current
    ON workflow.Policy([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Policy_Name_Global_Current
    ON workflow.Policy([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Policy_Id_Current
    ON workflow.Policy(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Policy_TenantId
    ON workflow.Policy(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Policy domain -- names the policy type that holds each policy.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'Policy';
GO
