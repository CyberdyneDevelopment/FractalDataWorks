-- The things each app holds (FDW-10000): a data set, a pipeline or a connection is in an app while there is a current row for the two, and one thing can be in
-- several apps. ResourceType is the kind as its domain states it; it is not constrained here, because every new domain that can be put in an app adds one. AppId and
-- ResourceId are durable Ids and not RowIds, because a change to either writes a new row of its own table. A deleted thing's rows are removed with it; the row of an
-- app that was deleted has no effect.
CREATE TABLE app.AppResource
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,AppId               UNIQUEIDENTIFIER   NOT NULL
        ,ResourceType        VARCHAR(128)       NOT NULL
        ,ResourceId          UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_AppResource PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_AppResource_Id
    ON app.AppResource(Id);
GO

CREATE INDEX IX_AppResource_IsCurrent
    ON app.AppResource(IsCurrent);
GO

CREATE INDEX IX_AppResource_IsDeleted
    ON app.AppResource(IsDeleted);
GO

CREATE INDEX IX_AppResource_ResourceType_ResourceId
    ON app.AppResource(ResourceType, ResourceId);
GO

-- The delete of an app closes its links by AppId, and that write seeks (FORCESEEK): it is refused without an index that leads with AppId and is not filtered.
CREATE INDEX IX_AppResource_AppId
    ON app.AppResource(AppId);
GO

CREATE UNIQUE INDEX UX_AppResource_Tenant_App_Resource_Current
    ON app.AppResource(TenantId, AppId, ResourceType, ResourceId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The things each app holds: one row for each tenant, app and thing.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'AppResource';
GO
