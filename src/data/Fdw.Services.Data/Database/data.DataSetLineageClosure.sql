-- =============================================================================
-- data.DataSetLineageClosure
--
-- The transitive closure of DataSet-to-DataSet lineage: one row per ancestor and
-- descendant pair, with the shortest number of hops between them.
--
-- A DataSet's sources are rows in data.DataSetSource. When a source is itself
-- another DataSet, SourceDataSetId names it - that is the only edge lineage
-- traverses. Walking it is recursive, and doing that walk in the application
-- meant reading every row of several containers and joining them in memory on
-- every request. Here the walk happens where the rows are, and a caller reads
-- one filtered container.
--
-- A view rather than a function because the configuration gateway addresses
-- containers, not parameterised calls: a caller filters this on AncestorId to
-- get everything downstream of a DataSet, or on DescendantId to get everything
-- upstream of one.
--
-- Depth is the SHORTEST path. Two DataSets can be connected by more than one
-- chain of sources, and the shortest is the one that answers "how far apart are
-- these" without double-counting a diamond.
--
-- A Graph data set (FDW-5296) reads through the components of its graph; its edges are the data sets those components name. What it only
-- INTENDS to read (story 9) is not an edge here, because no data flows through an intent: data.DataSetIntendedLineage lists those.
--
-- Direct edges only appear as Depth = 1; a DataSet is not its own ancestor, so
-- there are no Depth = 0 rows. A caller wanting the DataSet itself included adds
-- it, rather than this view asserting a self-edge that does not exist in the data.
-- =============================================================================
CREATE VIEW data.DataSetLineageClosure
AS
WITH Edge AS
    (
        -- A source row hangs from its DataSet's implementation, and the implementation from its
        -- DataSet, each by RowId; the lineage is between DataSets, so the descendant is that
        -- DataSet's Id, keeping both ends domain ids. A DataSet is Simple, Compound or Federated
        -- (FDW-1031), each with its own implementation table and its own owner column on the source row;
        -- a Variation has no sources and is the last edge below.
        SELECT
             DescendantId = d.Id
            ,AncestorId   = s.SourceDataSetId
        FROM data.DataSetSource s
        INNER JOIN data.SimpleDataSetConfiguration i
            ON i.RowId = s.SimpleDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        WHERE s.SourceDataSetId IS NOT NULL
          AND s.IsCurrent = 1
          AND s.IsDeleted = 0

        UNION ALL

        SELECT
             DescendantId = d.Id
            ,AncestorId   = s.SourceDataSetId
        FROM data.DataSetSource s
        INNER JOIN data.CompoundDataSetConfiguration i
            ON i.RowId = s.CompoundDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        WHERE s.SourceDataSetId IS NOT NULL
          AND s.IsCurrent = 1
          AND s.IsDeleted = 0

        UNION ALL

        SELECT
             DescendantId = d.Id
            ,AncestorId   = s.SourceDataSetId
        FROM data.DataSetSource s
        INNER JOIN data.FederatedDataSetConfiguration i
            ON i.RowId = s.FederatedDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        WHERE s.SourceDataSetId IS NOT NULL
          AND s.IsCurrent = 1
          AND s.IsDeleted = 0

        UNION ALL

        -- A variation is a data set that reads another: its parent view when it is a view of a view,
        -- otherwise the data set it varies (FDW-3638). The parent is a data.DataSet row too, so the
        -- edge joins the same ids as a source does.
        SELECT
             DescendantId = d.Id
            ,AncestorId   = CASE WHEN i.ParentVariationId IS NULL THEN i.BaseDataSetId ELSE i.ParentVariationId END
        FROM data.VariationDataSetConfiguration i
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        WHERE i.IsCurrent = 1
          AND i.IsDeleted = 0

        UNION ALL

        -- A Graph data set reads through the components of its graph (FDW-5296), not through data.DataSetSource, and a component names
        -- the data set it reads by NAME (DataSetName), as a pipeline component does, not by Id. Which component kinds take a data set
        -- is the component catalogue's declaration (ComponentTypes: DataSetSource's dataSet setting); this view does not list kinds, it
        -- reads the column, which only a component that declares the setting has set. The name is resolved to the data set's Id among the current data
        -- sets the caller may see, the Graph's own tenant first and then any other the caller sees; a name that resolves to none draws no edge.
        SELECT
             DescendantId = d.Id
            ,AncestorId   = anc.Id
        FROM data.GraphDataSetComponent c
        INNER JOIN data.GraphDataSetConfiguration i
            ON i.RowId = c.GraphDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        CROSS APPLY
            (
                SELECT TOP (1) a.Id
                FROM data.DataSet a
                WHERE a.[Name] = c.DataSetName
                  AND a.IsCurrent = 1
                  AND a.IsDeleted = 0
                ORDER BY CASE WHEN a.TenantId = d.TenantId THEN 0 ELSE 1 END, a.RowId
            ) anc
        WHERE c.DataSetName IS NOT NULL
          AND c.IsCurrent = 1
          AND c.IsDeleted = 0

        UNION ALL

        -- The same for a stage tool of a component: a lookup stage names the data set it brings columns from (LookupDataSet; '' when it
        -- names a store container instead).
        SELECT
             DescendantId = d.Id
            ,AncestorId   = anc.Id
        FROM data.GraphDataSetStageLookup l
        INNER JOIN data.GraphDataSetStage st
            ON st.RowId = l.GraphDataSetStageRowId
           AND st.IsCurrent = 1
           AND st.IsDeleted = 0
        INNER JOIN data.GraphDataSetComponent c
            ON c.RowId = st.GraphDataSetComponentRowId
           AND c.IsCurrent = 1
           AND c.IsDeleted = 0
        INNER JOIN data.GraphDataSetConfiguration i
            ON i.RowId = c.GraphDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        CROSS APPLY
            (
                SELECT TOP (1) a.Id
                FROM data.DataSet a
                WHERE a.[Name] = l.LookupDataSet
                  AND a.IsCurrent = 1
                  AND a.IsDeleted = 0
                ORDER BY CASE WHEN a.TenantId = d.TenantId THEN 0 ELSE 1 END, a.RowId
            ) anc
        WHERE l.LookupDataSet <> ''
          AND l.IsCurrent = 1
          AND l.IsDeleted = 0

        UNION ALL

        -- And a compute table bound to a data set (FromKind = 'DataSet'; the other kinds, Stage and Output, name no data set).
        SELECT
             DescendantId = d.Id
            ,AncestorId   = anc.Id
        FROM data.GraphDataSetStageComputeTable t
        INNER JOIN data.GraphDataSetStage st
            ON st.RowId = t.GraphDataSetStageRowId
           AND st.IsCurrent = 1
           AND st.IsDeleted = 0
        INNER JOIN data.GraphDataSetComponent c
            ON c.RowId = st.GraphDataSetComponentRowId
           AND c.IsCurrent = 1
           AND c.IsDeleted = 0
        INNER JOIN data.GraphDataSetConfiguration i
            ON i.RowId = c.GraphDataSetConfigurationRowId
           AND i.IsCurrent = 1
           AND i.IsDeleted = 0
        INNER JOIN data.DataSet d
            ON d.RowId = i.DataSetRowId
           AND d.IsCurrent = 1
           AND d.IsDeleted = 0
        CROSS APPLY
            (
                SELECT TOP (1) a.Id
                FROM data.DataSet a
                WHERE a.[Name] = t.FromName
                  AND a.IsCurrent = 1
                  AND a.IsDeleted = 0
                ORDER BY CASE WHEN a.TenantId = d.TenantId THEN 0 ELSE 1 END, a.RowId
            ) anc
        WHERE t.FromKind = 'DataSet'
          AND t.FromName IS NOT NULL
          AND t.IsCurrent = 1
          AND t.IsDeleted = 0
    )
,Closure AS
    (
        SELECT
             e.AncestorId
            ,e.DescendantId
            ,Depth = 1
        FROM Edge e

        UNION ALL

        -- Depth is capped rather than left to the server's 100-level recursion
        -- limit. A cycle in the source graph is a data error, and without a bound
        -- it surfaces as the whole query failing at level 100 rather than as a
        -- lineage result that stops descending. 32 is far deeper than any real
        -- chain and shallow enough that a cycle cannot be expensive.
        SELECT
             e.AncestorId
            ,c.DescendantId
            ,Depth = c.Depth + 1
        FROM Edge e
        INNER JOIN Closure c
            ON c.AncestorId = e.DescendantId
        WHERE c.Depth < 32
    )
SELECT
     AncestorId
    ,DescendantId
    ,Depth = MIN(Depth)
FROM Closure
GROUP BY AncestorId, DescendantId;
GO
