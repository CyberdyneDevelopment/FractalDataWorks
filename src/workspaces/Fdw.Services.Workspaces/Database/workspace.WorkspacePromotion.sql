-- Why: the record of a promotion (FDW-8982): one row for each item a Data Development workspace handed to a Permanent one, kept under the
-- target workspace the way workspace.WorkspaceResource is. The item keeps its Id when it moves, so this row is the only trace of where it came from.
-- Every value is stated by the application, so none has a DEFAULT: who promoted it, when, and from which workspace.
CREATE TABLE workspace.WorkspacePromotion
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        -- Why: the label of the item when it moved (a data set's or a store's name), so the record still reads after the item is renamed or deleted.
        ,[Name]                VARCHAR(200)      NOT NULL
        ,FromWorkspaceId       UNIQUEIDENTIFIER   NOT NULL
        -- Why: deliberately NO CHECK constraint, for the reason workspace.WorkspaceResource states: the kind set grows with every service domain.
        ,ResourceType          VARCHAR(50)       NOT NULL
        ,ResourceId            UNIQUEIDENTIFIER   NOT NULL
        ,PromotedByUserId      UNIQUEIDENTIFIER   NOT NULL
        ,PromotedAt            DATETIMEOFFSET     NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- The Id of the TARGET workspace, which a save of the workspace keeps (as workspace.WorkspaceResource holds it). Last in the table.
        ,WorkspaceConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WorkspacePromotion PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WorkspacePromotion_Id
    ON workspace.WorkspacePromotion(Id);
GO

CREATE INDEX IX_WorkspacePromotion_IsCurrent
    ON workspace.WorkspacePromotion(IsCurrent);
GO

CREATE INDEX IX_WorkspacePromotion_IsDeleted
    ON workspace.WorkspacePromotion(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspacePromotion_Id_Current
    ON workspace.WorkspacePromotion(Id)
    WHERE IsCurrent = 1;
GO

-- Why: what arrived in a workspace, and what left a workspace, are the two reads of the promotions route.
CREATE INDEX IX_WorkspacePromotion_WorkspaceId
    ON workspace.WorkspacePromotion(WorkspaceConfigurationId);
GO

CREATE INDEX IX_WorkspacePromotion_FromWorkspaceId
    ON workspace.WorkspacePromotion(FromWorkspaceId);
GO

-- The column holds the Id of the workspace (the Id of its row in workspace.DataWorkspaceConfiguration or workspace.DataDevelopmentWorkspaceConfiguration), not a RowId; no FOREIGN KEY for the reason workspace.WorkspaceResource states.
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.DataWorkspaceConfiguration,workspace.DataDevelopmentWorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspacePromotion',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
