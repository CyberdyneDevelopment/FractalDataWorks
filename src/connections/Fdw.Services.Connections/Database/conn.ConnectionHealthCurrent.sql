-- Why: the current health status of every connection — one row per connection with its most recent
-- probe result (Status='Unknown' when never probed). It reads through conn.Connection AND
-- conn.ConnectionHealthCheck, both of which carry the security.ConnPolicy RLS filter, so the view is
-- automatically tenant-scoped: a caller in a tenant sees only their own connections' health, with no
-- separate policy needed on the view itself (FDW-623).
CREATE VIEW conn.ConnectionHealthCurrent
WITH SCHEMABINDING
AS
SELECT
     c.Id                AS ConnectionId
    ,c.[Name]            AS ConnectionName
    ,c.TenantId          AS TenantId
    ,c.VisibilityGroupId AS VisibilityGroupId
    ,COALESCE(h.Status, N'Unknown') AS Status
    ,h.IsHealthy         AS IsHealthy
    ,h.ResponseTimeMs    AS ResponseTimeMs
    ,h.ErrorMessage      AS ErrorMessage
    ,h.CheckedAt         AS LastCheckedAt
FROM conn.[Connection] c
OUTER APPLY
    (
        SELECT TOP (1)
             x.Status
            ,x.IsHealthy
            ,x.ResponseTimeMs
            ,x.ErrorMessage
            ,x.CheckedAt
        FROM conn.ConnectionHealthCheck x
        WHERE x.ConnectionId = c.Id
        ORDER BY x.CheckedAt DESC, x.RowId DESC
    ) h
WHERE c.IsCurrent = 1
  AND c.IsDeleted = 0;
GO
