-- FDW-8143 scenario fixture teardown: puts back part 1 of the data set description setup-search-broken.sql broke, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataSet=<data set name> -i teardown-search-broken.sql
-- Required, with no default. Restart the host afterwards, then delete the data set through the API. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-search-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
UPDATE d SET IsCurrent = 1
FROM catalog.Description d
WHERE d.DescriptionType = 'DataSet' AND d.ThingName = N'$(DataSet)' AND d.Ordinal = 1 AND d.IsCurrent = 0 AND d.IsDeleted = 0
  AND d.RowId = (SELECT TOP (1) x.RowId FROM catalog.Description x
                 WHERE x.DescriptionType = d.DescriptionType AND x.ThingName = d.ThingName AND x.Ordinal = 1 AND x.IsDeleted = 0 ORDER BY x.RowId DESC)
  AND NOT EXISTS (SELECT 1 FROM catalog.Description c
                  WHERE c.DescriptionType = d.DescriptionType AND c.ThingName = d.ThingName AND c.Ordinal = 1 AND c.IsCurrent = 1 AND c.IsDeleted = 0);
PRINT 'part 1 restored: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 1)';
GO
