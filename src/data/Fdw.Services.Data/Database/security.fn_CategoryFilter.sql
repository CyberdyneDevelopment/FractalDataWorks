-- Why: the READ predicate for catalog.Category (FDW-1541). A category is readable with the data set that sits under it, and with the path to
-- it: anyone who can read a data set can read the category it cites, and the categories above that one, because a reader who sees a node but
-- not its parent has a tree that is not a tree and every screen that loads it fails (Mike, 2026-10-15: "anyone who can see a data set can also
-- see the category it sits under, and the path to it").
--
-- A category row is admitted when EITHER
--   * security.fn_TenantFilter admits it (the tenancy rule every table has: own tenant, shared tenants, organisation membership), OR
--   * the category, or any category BELOW it at any depth, is cited by a current data set (simple, compound, federated or graph) that the
--     caller can itself read. Reading the data set is decided by security.fn_TenantFilter applied to the data set's own TenantId and
--     VisibilityGroupId, written out here because the security policies of the tables read inside a predicate are not applied to those reads
--     (tested: without the explicit check a caller read another tenant's category chain through a data set it could not read).
--
-- It reads only tables Fdw.Services.Data owns (FDW-9606), so the package that creates catalog.Category also ships this function and the
-- policy that calls it: no set of packages can have the table without its filter. A glossary term (catalog.GlossaryTerm, Fdw.Services.Quality)
-- therefore does not open the category it sits under. The glossary routes refuse filing a term under a category one of its readers cannot
-- read (CategoryInvalid, 400, FDW-9615: the scope rule a category's parent meets); a term stored across scopes before that fails that
-- reader's tree loudly (CategoryTreeUnsound) and never reads another tenant's category.
--
-- What it does not do: it grants no WRITE (security.fn_TenantWriteFilter still judges every insert, update and delete, so a category made
-- readable here is read-only to a caller who may not write it), and it does not make the data set's implementation rows of the category
-- (catalog.*CategoryConfiguration) readable: the category tree reads the domain table alone.
--
-- The descent is capped at 50 levels so a stored loop (A under B under A, which the tree reader reports as unsound) cannot make this predicate
-- fail the read with a recursion error.
CREATE FUNCTION security.fn_CategoryFilter(
    @Id                  UNIQUEIDENTIFIER
    ,@TenantId           UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
WITH Below AS (
    SELECT c.Id, 1 AS Depth
    FROM catalog.Category c
    WHERE c.Id = @Id AND c.IsCurrent = 1 AND c.IsDeleted = 0
    UNION ALL
    SELECT ch.Id, b.Depth + 1
    FROM catalog.Category ch
    JOIN Below b ON ch.ParentCategoryId = b.Id
    WHERE ch.IsCurrent = 1 AND ch.IsDeleted = 0 AND b.Depth < 50
)
SELECT 1 AS fn_result
WHERE EXISTS (SELECT 1 FROM security.fn_TenantFilter(@TenantId, @VisibilityGroupId))
   OR EXISTS (
        SELECT 1 FROM Below b
        JOIN data.SimpleDataSetConfiguration d ON d.CategoryId = b.Id AND d.IsCurrent = 1 AND d.IsDeleted = 0
        CROSS APPLY security.fn_TenantFilter(d.TenantId, d.VisibilityGroupId) visible
   )
   OR EXISTS (
        SELECT 1 FROM Below b
        JOIN data.CompoundDataSetConfiguration d ON d.CategoryId = b.Id AND d.IsCurrent = 1 AND d.IsDeleted = 0
        CROSS APPLY security.fn_TenantFilter(d.TenantId, d.VisibilityGroupId) visible
   )
   OR EXISTS (
        SELECT 1 FROM Below b
        JOIN data.FederatedDataSetConfiguration d ON d.CategoryId = b.Id AND d.IsCurrent = 1 AND d.IsDeleted = 0
        CROSS APPLY security.fn_TenantFilter(d.TenantId, d.VisibilityGroupId) visible
   )
   OR EXISTS (
        SELECT 1 FROM Below b
        JOIN data.GraphDataSetConfiguration d ON d.CategoryId = b.Id AND d.IsCurrent = 1 AND d.IsDeleted = 0
        CROSS APPLY security.fn_TenantFilter(d.TenantId, d.VisibilityGroupId) visible
   );
GO
