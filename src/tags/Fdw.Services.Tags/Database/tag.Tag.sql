-- The Tag domain (FDW-3669): Id, Name, Domain and Implementation, plus who owns the tag. A tag names a thing's kind of grouping and
-- carries nothing else; which things carry it is held only in the link tables, one per taggable kind (data.DataSetTag, pipe.PipelineTag,
-- data.DataStoreTag, conn.ConnectionTag, sched.ScheduleTag, calc.CalculationTag). Its description lives in catalog.Description (FDW-6208).
-- OwnerKind and OwnerId say whose tag it is: the tenant, one of its organizations or one of its workspaces. A tag does not move between
-- owners; the tag service refuses a change of owner, so the owner columns never change after the row is made.
-- The Id is unique across every row (UX_Tag_Id) so the link tables can reference it with a foreign key.
CREATE TABLE tag.Tag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(100)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        -- Tenant, Organization or Workspace: a closed set, the same reasoning as CK_WorkspaceResource_Relationship.
        ,OwnerKind           VARCHAR(20)       NOT NULL
        -- The Id of the tenant, organization or workspace named by OwnerKind.
        ,OwnerId             UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_Tag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_Tag_OwnerKind CHECK (OwnerKind IN ('Tenant', 'Organization', 'Workspace'))
    );
GO

CREATE INDEX IX_Tag_IsCurrent
    ON tag.Tag(IsCurrent);
GO

CREATE INDEX IX_Tag_IsDeleted
    ON tag.Tag(IsDeleted);
GO

CREATE INDEX IX_Tag_Name
    ON tag.Tag([Name]);
GO

CREATE INDEX IX_Tag_TenantId
    ON tag.Tag(TenantId);
GO

CREATE INDEX IX_Tag_Owner
    ON tag.Tag(OwnerKind, OwnerId);
GO

-- Why unfiltered: a link table references a tag by Id with a foreign key, which needs a key that holds for every row, not only the
-- current ones. The tag service never re-versions a tag row (a rename and a description change are in place; an owner change is refused).
CREATE UNIQUE INDEX UX_Tag_Id
    ON tag.Tag(Id);
GO

-- Why: a name is unique across the tag set of one tenant -- its tenant tags, its organization tags and its workspace tags together --
-- so a workspace has every tag of its organization and tenant under one name each, and no two meanings share a name (FDW-3669).
-- The comparison follows the database collation, which is case-insensitive.
CREATE UNIQUE INDEX UX_Tag_TenantId_Name_Current
    ON tag.Tag(TenantId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Tag domain -- names the implementation that holds each Tag, and the tenant, organization or workspace that owns it.',
    @level0type = N'SCHEMA', @level0name = N'tag',
    @level1type = N'TABLE',  @level1name = N'Tag';
GO
