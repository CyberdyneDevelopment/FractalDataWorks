-- =============================================================================
-- data.DataSetIntendedLineage
--
-- What an abstract Graph data set says it INTENDS to read (FDW-5296, story 9 stores it): one row per current intent, with the Id of
-- the Graph data set it hangs from. An intent is a line from a data store, or from another data set, to the data set, with no
-- container, mapping or filter chosen. It is not an edge of data.DataSetLineageClosure: no data flows through an intent, so the
-- closure and everything reading it keep meaning "data moves along this". A caller drawing lineage reads this view as well and marks
-- each row INTENDED.
--
-- IntentKind is the name of a GraphIntentKinds option. A DataSet intent names AncestorId (the logical Id it cites) and the name it
-- cited; a DataStore intent names DataStoreName and no data set. There is no foreign key behind either: a store can be external, and
-- an abstract data set can point at another that is abstract too. A row whose store or data set is not visible to the caller is still
-- listed; the caller draws an edge only to what it can see.
-- =============================================================================
CREATE VIEW data.DataSetIntendedLineage
AS
SELECT
     DescendantId      = d.Id
    ,IntentKind        = n.IntentKind
    ,AncestorId        = n.SourceDataSetId
    ,SourceDataSetName = n.SourceDataSetName
    ,DataStoreName     = n.DataStoreName
    ,Ordinal           = n.Ordinal
FROM data.GraphDataSetIntent n
INNER JOIN data.GraphDataSetConfiguration i
    ON i.RowId = n.GraphDataSetConfigurationRowId
   AND i.IsCurrent = 1
   AND i.IsDeleted = 0
INNER JOIN data.DataSet d
    ON d.RowId = i.DataSetRowId
   AND d.IsCurrent = 1
   AND d.IsDeleted = 0
WHERE n.IsCurrent = 1
  AND n.IsDeleted = 0;
GO
