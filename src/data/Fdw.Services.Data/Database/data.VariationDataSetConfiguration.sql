-- The Variation implementation of DataSet: a data set that is a view of another data set (FDW-3638). It holds no fields
-- of its own; it reads its base data set and applies every filter in its chain, parent first (FDW-1032).
-- Two kinds of variation share this table, told apart by who owns them: a workspace owns a Scoped variation (a data set a
-- workspace has as its own view of a main one, OwnerWorkspaceId), a user owns a data view (a saved chart of a data set,
-- OwnerUserId). CK_VariationDataSetConfiguration_Owner enforces exactly one owner. Encoding and ChartType hold the chart
-- of a data view and are NULL for a Scoped variation.
-- Reached only through its domain row -- DataSetRowId is the foreign key to the domain row in data.DataSet, where the
-- variation's Name is unique per tenant (a Scoped variation's Name is the workspace name and VariationName joined by "/",
-- set once when it is created; a data view's Name is its VariationName: letters, digits and dashes only, so it can never
-- collide with the slash form). The implementation carries no Id of its own.
-- BaseDataSetId is the ROOT data set for every variation, so one query by it lists every variation of a data set. It cites the
-- logical Id of the data.DataSet row it varies with no foreign key: the domain row is versioned on write, so its Id repeats across versions. The
-- API checks the root data set exists where a variation is created, and refuses to retire a data set a variation still cites.
-- ParentVariationId is a citation with no foreign key: a view may be a view of another view (FDW-1032), the parent is
-- checked where a view is created, a view is not deleted while another cites it, and it is NULL when the parent is the data
-- set itself. Nothing changes a view's parent after it is created, so a cycle cannot form; the depth is capped where a view
-- is created. OwnerWorkspaceId cites the logical Id of the workspace.Workspace row it names.
-- StoredFilters is the stored filter tree (the body shape of the data route's filter): the data route adds the filter of every
-- view in the chain, parent first, to the request's own. It is not called Filters because a data set already has a Filters
-- property (the conditions of IDataSetImplementationConfiguration), and one class carries both.
-- ClassificationId is the variation's own data classification, set when it is created (FDW-1027).
CREATE TABLE data.VariationDataSetConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,DataSetRowId        INT                NOT NULL
        ,VariationName       VARCHAR(200)      NOT NULL
        ,DisplayName         VARCHAR(200)      NULL
        ,Abbreviation        VARCHAR(20)       NULL
        ,OwnerWorkspaceId    UNIQUEIDENTIFIER   NULL
        ,OwnerUserId         UNIQUEIDENTIFIER   NULL
        ,BaseDataSetId       UNIQUEIDENTIFIER   NOT NULL
        ,ParentVariationId   UNIQUEIDENTIFIER   NULL
        ,StoredFilters       VARCHAR(MAX)       NULL
        ,Encoding            VARCHAR(MAX)       NULL
        ,ChartType           VARCHAR(100)       NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId    INT                NOT NULL DEFAULT (470168002)
        ,CreatedAt           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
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
        ,CONSTRAINT CK_VariationDataSetConfiguration_Owner CHECK ((OwnerWorkspaceId IS NOT NULL AND OwnerUserId IS NULL) OR (OwnerWorkspaceId IS NULL AND OwnerUserId IS NOT NULL))
        ,CONSTRAINT CK_VariationDataSetConfiguration_Chart CHECK (OwnerUserId IS NOT NULL OR (Encoding IS NULL AND ChartType IS NULL))
        ,CONSTRAINT FK_VariationDataSetConfiguration_DataSet FOREIGN KEY (DataSetRowId) REFERENCES data.DataSet(RowId)
        ,CONSTRAINT FK_VariationDataSetConfiguration_Workspace FOREIGN KEY (OwnerWorkspaceId) REFERENCES workspace.Workspace(Id)
        ,CONSTRAINT PK_VariationDataSetConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_VariationDataSetConfiguration_IsCurrent
    ON data.VariationDataSetConfiguration(IsCurrent);
GO

CREATE INDEX IX_VariationDataSetConfiguration_IsDeleted
    ON data.VariationDataSetConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_VariationDataSetConfiguration_DataSetRowId_Current
    ON data.VariationDataSetConfiguration(DataSetRowId)
    WHERE IsCurrent = 1;
GO

-- Why: a Scoped variation's own name (VariationName) is unique per tenant AND workspace: two workspaces can each own a
-- "Students". Its Name in data.DataSet, the workspace name and this one joined, already says so; this index is what a lookup
-- by workspace and name reads. A data view has no workspace, so its rows share the NULL owner and its name is unique per
-- tenant here as well.
CREATE UNIQUE INDEX UX_VariationDataSetConfiguration_Owner_VariationName_Tenant_Current
    ON data.VariationDataSetConfiguration(OwnerWorkspaceId, VariationName, TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: the views of a view are listed, and a view is not deleted while another cites it as its parent.
CREATE INDEX IX_VariationDataSetConfiguration_ParentVariationId
    ON data.VariationDataSetConfiguration(ParentVariationId)
    WHERE ParentVariationId IS NOT NULL;
GO

-- Why: a workspace's variations are listed, and a main data set's variations are counted before it is deleted.
CREATE INDEX IX_VariationDataSetConfiguration_OwnerWorkspaceId
    ON data.VariationDataSetConfiguration(OwnerWorkspaceId);
GO

CREATE INDEX IX_VariationDataSetConfiguration_BaseDataSetId
    ON data.VariationDataSetConfiguration(BaseDataSetId);
GO

-- Why: a user's data views are listed.
CREATE INDEX IX_VariationDataSetConfiguration_OwnerUserId
    ON data.VariationDataSetConfiguration(OwnerUserId);
GO

CREATE INDEX IX_VariationDataSetConfiguration_TenantId
    ON data.VariationDataSetConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataSetRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_VariationDataSetConfiguration_DataSetRowId
    ON data.VariationDataSetConfiguration(DataSetRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Variation implementation of DataSet: a data set that is a view of another data set, owned by a workspace (Scoped) or a user (data view).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'VariationDataSetConfiguration';
GO
