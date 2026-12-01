-- Why: Maps a VisibilityGroupId to the orgs that can see rows with that group.
-- Small table — distinct sharing combinations reused across many rows.
-- RLS predicate joins here to check if user's org is in the row's visibility group.
--
-- GroupType discriminates two row shapes:
--   'Org'        — standard org-membership rows. OrgId is populated; the predicate
--                  checks that the caller's org is a member of the group.
--   'Restricted' — sentinel marker rows. OrgId IS NULL (there are no org members);
--                  the predicate allows access only in system context
--                  (SESSION_CONTEXT('System') = '1'). No key or permission admits a
--                  user: a secret is used by the platform, never read by a person
--                  (FDW-1086).
--                  Why NULL OrgId: a Restricted group does not represent any org
--                  membership — forcing a dummy OrgId would be misleading and would
--                  incorrectly trigger the Org branch of the predicate.
CREATE TABLE security.VisibilityGroup
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,GroupId              UNIQUEIDENTIFIER   NOT NULL
        ,GroupType            VARCHAR(50)       NOT NULL
        ,OrgId                UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CONSTRAINT PK_VisibilityGroup PRIMARY KEY CLUSTERED (RowId)
        -- Why: GroupType must be one of the two known discriminator values.
        ,CONSTRAINT CK_VisibilityGroup_GroupType CHECK (GroupType IN (N'Org', N'Restricted'))
        -- Why: Org rows require an OrgId; Restricted rows must have NULL OrgId.
        ,CONSTRAINT CK_VisibilityGroup_OrgId_Required_For_Org CHECK (
            (GroupType = N'Org'        AND OrgId IS NOT NULL)
            OR (GroupType = N'Restricted' AND OrgId IS NULL)
        )
    );
GO

-- Why: Lookup by GroupId is the hot path in the fn_TenantFilter predicate.
-- Include GroupType so the predicate can filter on GroupType without a table fetch.
CREATE INDEX IX_VisibilityGroup_GroupId
    ON security.VisibilityGroup(GroupId, GroupType, OrgId);
GO

EXEC sys.sp_addextendedproperty
    @name       = N'MS_Description',
    @value      = N'Maps a VisibilityGroupId to the orgs that can see rows tagged with that group. GroupType=''Org'' rows carry OrgId membership; GroupType=''Restricted'' rows (OrgId IS NULL) gate access to system context only.',
    @level0type = N'SCHEMA', @level0name = N'security',
    @level1type = N'TABLE',  @level1name = N'VisibilityGroup';
GO

EXEC sys.sp_addextendedproperty
    @name       = N'MS_Description',
    @value      = N'Discriminator: ''Org'' (org-membership row, OrgId NOT NULL) or ''Restricted'' (secrets gate, OrgId NULL).',
    @level0type = N'SCHEMA', @level0name = N'security',
    @level1type = N'TABLE',  @level1name = N'VisibilityGroup',
    @level2type = N'COLUMN', @level2name = N'GroupType';
GO

EXEC sys.sp_addextendedproperty
    @name       = N'MS_Description',
    @value      = N'Org that is a member of this group (NULL for GroupType=''Restricted'' rows).',
    @level0type = N'SCHEMA', @level0name = N'security',
    @level1type = N'TABLE',  @level1name = N'VisibilityGroup',
    @level2type = N'COLUMN', @level2name = N'OrgId';
GO
