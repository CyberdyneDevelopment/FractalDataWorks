-- =============================================================================
-- data.DataSetVariationList
--
-- The current variations as one row each, with the fields a list of variations shows (FDW-3638): the data set's
-- Id and Name from data.DataSet, and everything else from data.VariationDataSetConfiguration. A variation is a
-- data set whose domain row holds only Id, Name, Domain and Implementation, so a lookup by owner, by the data
-- set it varies, by its parent or by its own name needs both tables; this view is that join, read as one
-- container, because the configuration gateway addresses containers and not joins.
--
-- VariationKind is told from the owner: a workspace owns a Scoped variation, a user owns a DataView.
-- A variation's description is the one of its data set, kept in catalog.Description in the language of the caller's tenant, which a view cannot know; the list
-- provider fills it from there for each page (FDW-6208), so the view carries no description.
-- Read only. Writes go to data.DataSet and data.VariationDataSetConfiguration through the data set provider.
-- =============================================================================
CREATE VIEW data.DataSetVariationList
AS
SELECT
     RowId              = d.RowId
    ,Id                 = d.Id
    ,[Name]             = d.[Name]
    ,Domain             = d.Domain
    ,Implementation     = d.Implementation
    ,VariationName      = v.VariationName
    ,VariationKind      = CASE WHEN v.OwnerWorkspaceId IS NOT NULL THEN 'Scoped' ELSE 'DataView' END
    ,DisplayName        = v.DisplayName
    ,OwnerWorkspaceId   = v.OwnerWorkspaceId
    ,OwnerUserId        = v.OwnerUserId
    ,BaseDataSetId      = v.BaseDataSetId
    ,ParentVariationId  = v.ParentVariationId
    ,StoredFilters      = v.StoredFilters
    ,ClassificationId   = v.ClassificationId
    ,CreatedAt          = v.CreatedAt
    ,TenantId           = d.TenantId
    ,VisibilityGroupId  = d.VisibilityGroupId
    ,IsCurrent          = d.IsCurrent
    ,IsDeleted          = d.IsDeleted
FROM data.DataSet d
INNER JOIN data.VariationDataSetConfiguration v
    ON v.DataSetRowId = d.RowId
   AND v.IsCurrent = 1
   AND v.IsDeleted = 0
WHERE d.Implementation = 'Variation';
GO
