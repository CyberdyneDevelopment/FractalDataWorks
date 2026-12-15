-- The Tag implementation: everything a Tag carries beyond its name and owner. Reached only through its domain row --
-- TagRowId is the foreign key to the domain row; the implementation carries no Id of its own. A tag's description is a row of
-- catalog.Description under the description type Tag (FDW-6208), not a column here.
CREATE TABLE tag.TagConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,TagRowId            INT                NOT NULL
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
        ,CONSTRAINT FK_TagConfiguration_Tag FOREIGN KEY (TagRowId) REFERENCES tag.Tag(RowId)
        ,CONSTRAINT PK_TagConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TagConfiguration_IsCurrent
    ON tag.TagConfiguration(IsCurrent);
GO

CREATE INDEX IX_TagConfiguration_IsDeleted
    ON tag.TagConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_TagConfiguration_TagRowId_Current
    ON tag.TagConfiguration(TagRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_TagConfiguration_TenantId
    ON tag.TagConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Tag configuration.',
    @level0type = N'SCHEMA', @level0name = N'tag',
    @level1type = N'TABLE',  @level1name = N'TagConfiguration';
GO
