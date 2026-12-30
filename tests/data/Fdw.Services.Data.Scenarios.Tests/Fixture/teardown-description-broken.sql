-- FDW-8144 scenario fixture teardown: puts back part 1 of the description setup-description-broken.sql broke, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v Type=<DataContainer, DataStore or DataSet> Thing=<name> -i teardown-description-broken.sql
-- Both are required and have no default. Restart the host afterwards; then delete what was created through the API. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-description-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
UPDATE d SET IsCurrent = 1
FROM catalog.Description d
WHERE d.DescriptionType = N'$(Type)' AND d.ThingName = N'$(Thing)' AND d.Ordinal = 1 AND d.IsCurrent = 0 AND d.IsDeleted = 0
  AND d.RowId = (SELECT TOP (1) x.RowId FROM catalog.Description x
                 WHERE x.DescriptionType = d.DescriptionType AND x.ThingName = d.ThingName AND x.Ordinal = 1 AND x.IsDeleted = 0 ORDER BY x.RowId DESC)
  AND NOT EXISTS (SELECT 1 FROM catalog.Description c
                  WHERE c.DescriptionType = d.DescriptionType AND c.ThingName = d.ThingName AND c.Ordinal = 1 AND c.IsCurrent = 1 AND c.IsDeleted = 0);
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 1 of exactly one description was expected to be restored', 1;
PRINT 'part 1 restored';
GO
