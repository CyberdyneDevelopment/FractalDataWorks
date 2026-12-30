-- FDW-8007 scenario fixture, step 2 of 2: declares KindOrders, KindCustomers and KindClosed under the scenario data store, in ConfigurationDb.
--   KindClosed asks for the permission scenario:kind-closed, which no scenario person holds (FDW-11100).
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataStore=<data store> Path=<path> -i setup-kinds-configuration.sql
--   The data store and its path must EXIST and reach the data database where setup-kinds-data.sql ran; the path's name equals its schema there.
--   This script creates neither, and touches no connection. KindRegions is not declared here: the scenarios that need it create a second data store
--   over the same connection through the API, with that container, and delete it.
-- Both are required and have no default. Idempotent. Restart the host after this script and after its teardown: container declarations are cached.
-- Written from the declaration pattern of setup-configuration.sql. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-kinds-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
INSERT INTO data.DataContainer (Id, DataPathRowId, Name, TypeId, RequiredPermission, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), p.RowId, v.ContainerName, 'Table', v.RequiredPermission, 470168002, 1, 0
FROM (VALUES (N'$(DataStore)', N'$(Path)', N'KindOrders', NULL), (N'$(DataStore)', N'$(Path)', N'KindCustomers', NULL),
             (N'$(DataStore)', N'$(Path)', N'KindClosed', 'scenario:kind-closed')) v(StoreName, PathName, ContainerName, RequiredPermission)
JOIN data.DataStore s ON s.Name = v.StoreName AND s.IsCurrent = 1 AND s.IsDeleted = 0
JOIN data.DataPath p ON p.DataStoreConfigurationRowId = (SELECT RowId FROM data.DataStoreConfiguration WHERE DataStoreRowId = s.RowId AND IsCurrent = 1 AND IsDeleted = 0)
                    AND p.Name = v.PathName AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE NOT EXISTS (SELECT 1 FROM data.DataContainer x WHERE x.DataPathRowId = p.RowId AND x.Name = v.ContainerName AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'containers declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerField (Id, DataContainerRowId, Name, DataType, IsNullable, Ordinal, MaxLength, IsSystemProvided, FrameworkDataType, DatumTypeId, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'Id', N'int', 0, 1, NULL, 0, N'Int32', 1336224043, 470168002, 1, 0
FROM data.DataContainer c
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerField x WHERE x.DataContainerRowId = c.RowId AND x.Name = N'Id' AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
-- A container with no key is refused by every paged read, so each declares the Surrogate key on its Id.
INSERT INTO data.DataContainerKey (Id, DataContainerRowId, Name, TypeId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'PK_Scenario_' + c.Name, 'Surrogate', 1, 0
FROM data.DataContainer c
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKey k WHERE k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0);
PRINT 'keys declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerKeyField (Id, DataContainerFieldId, DataContainerKeyRowId, KeyType, Ordinal, IsCurrent, IsDeleted)
SELECT NEWID(), f.Id, k.RowId, 'Surrogate', 0, 1, 0
FROM data.DataContainer c
JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0
JOIN data.DataContainerField f ON f.DataContainerRowId = c.RowId AND f.Name = N'Id' AND f.IsCurrent = 1 AND f.IsDeleted = 0
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKeyField x WHERE x.DataContainerFieldId = f.Id AND x.DataContainerKeyRowId = k.RowId AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'key fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
-- Stop rather than leave a container the routes will refuse: all three must be declared, each with a key field.
IF (SELECT COUNT(*) FROM data.DataContainer c
    JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.IsCurrent = 1 AND k.IsDeleted = 0
    JOIN data.DataContainerKeyField kf ON kf.DataContainerKeyRowId = k.RowId AND kf.IsCurrent = 1 AND kf.IsDeleted = 0
    WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed') AND c.IsCurrent = 1 AND c.IsDeleted = 0) < 3
    THROW 50002, N'a data set kind fixture container is missing or has no key', 1;
GO
