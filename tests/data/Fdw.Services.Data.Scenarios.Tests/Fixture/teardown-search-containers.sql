-- FDW-8144 scenario fixture teardown: removes the containers SearchOwn, SearchParts and SearchBare, their keys, fields and descriptions, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -i teardown-search-containers.sql
-- Deletes only what setup-search-containers.sql made. Restart the host afterwards. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-search-containers.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DELETE i
FROM catalog.DescriptionConfiguration i
JOIN catalog.Description d ON d.RowId = i.DescriptionRowId
WHERE d.DescriptionType = 'DataContainer' AND d.ThingName IN ('SearchOwn', 'SearchParts', 'SearchBare');
DELETE FROM catalog.Description WHERE DescriptionType = 'DataContainer' AND ThingName IN ('SearchOwn', 'SearchParts', 'SearchBare');
PRINT 'description parts removed: ' + CAST(@@ROWCOUNT AS VARCHAR(10));
DELETE kf
FROM data.DataContainerKeyField kf
JOIN data.DataContainerKey k ON k.RowId = kf.DataContainerKeyRowId
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare');
DELETE k
FROM data.DataContainerKey k
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare');
DELETE f
FROM data.DataContainerField f
JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare');
DELETE FROM data.DataContainer WHERE Name IN (N'SearchOwn', N'SearchParts', N'SearchBare');
PRINT 'containers removed: ' + CAST(@@ROWCOUNT AS VARCHAR(10));
GO
