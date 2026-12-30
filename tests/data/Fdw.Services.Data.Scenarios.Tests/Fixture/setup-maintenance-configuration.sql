-- FDW-10373 scenario fixture, step 3 of 3: declares the table ScenarioMaintenanceRows as a container under the scenario data store, in ConfigurationDb: the columns Id and RowKind, and the Surrogate key on Id.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataStore=<data store> Path=<path> -i setup-maintenance-configuration.sql
--   The data store and its path must EXIST and reach the data database where setup-maintenance-view.sql ran; the path's name equals its schema there.
-- Both are required and have no default. Idempotent. Restart the host after this script and after its teardown: container declarations are cached.
-- Written from the declaration pattern of setup-convert-configuration.sql.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-maintenance-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
INSERT INTO data.DataContainer (Id, DataPathRowId, Name, TypeId, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), p.RowId, N'ScenarioMaintenanceRows', 'Table', 470168002, 1, 0
FROM data.DataStore s
JOIN data.DataPath p ON p.DataStoreConfigurationRowId = (SELECT RowId FROM data.DataStoreConfiguration WHERE DataStoreRowId = s.RowId AND IsCurrent = 1 AND IsDeleted = 0)
                    AND p.Name = N'$(Path)' AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE s.Name = N'$(DataStore)' AND s.IsCurrent = 1 AND s.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainer x WHERE x.DataPathRowId = p.RowId AND x.Name = N'ScenarioMaintenanceRows' AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'containers declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 1 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerField (Id, DataContainerRowId, Name, DataType, IsNullable, Ordinal, MaxLength, IsSystemProvided, FrameworkDataType, DatumTypeId, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, f.Name, f.DataType, 0, f.Ordinal, f.MaxLength, 0, f.FrameworkDataType, 1336224043, 470168002, 1, 0
FROM data.DataContainer c
CROSS JOIN (VALUES (N'Id', N'int', 1, CAST(NULL AS INT), N'Int32'), (N'RowKind', N'nvarchar', 2, 40, N'String')) f(Name, DataType, Ordinal, MaxLength, FrameworkDataType)
WHERE c.Name = N'ScenarioMaintenanceRows' AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerField x WHERE x.DataContainerRowId = c.RowId AND x.Name = f.Name AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 2 on a first run, 0 on a second)';
GO
-- A container with no key is refused by every paged read, so it declares the Surrogate key on its Id.
INSERT INTO data.DataContainerKey (Id, DataContainerRowId, Name, TypeId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'PK_Scenario_ScenarioMaintenanceRows', 'Surrogate', 1, 0
FROM data.DataContainer c
WHERE c.Name = N'ScenarioMaintenanceRows' AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKey k WHERE k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_ScenarioMaintenanceRows' AND k.IsCurrent = 1 AND k.IsDeleted = 0);
INSERT INTO data.DataContainerKeyField (Id, DataContainerFieldId, DataContainerKeyRowId, KeyType, Ordinal, IsCurrent, IsDeleted)
SELECT NEWID(), f.Id, k.RowId, 'Surrogate', 0, 1, 0
FROM data.DataContainer c
JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_ScenarioMaintenanceRows' AND k.IsCurrent = 1 AND k.IsDeleted = 0
JOIN data.DataContainerField f ON f.DataContainerRowId = c.RowId AND f.Name = N'Id' AND f.IsCurrent = 1 AND f.IsDeleted = 0
WHERE c.Name = N'ScenarioMaintenanceRows' AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKeyField x WHERE x.DataContainerFieldId = f.Id AND x.DataContainerKeyRowId = k.RowId AND x.IsCurrent = 1 AND x.IsDeleted = 0);
GO
IF (SELECT COUNT(*) FROM data.DataContainer c
    JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.IsCurrent = 1 AND k.IsDeleted = 0
    JOIN data.DataContainerKeyField kf ON kf.DataContainerKeyRowId = k.RowId AND kf.IsCurrent = 1 AND kf.IsDeleted = 0
    WHERE c.Name = N'ScenarioMaintenanceRows' AND c.IsCurrent = 1 AND c.IsDeleted = 0) <> 1
    OR (SELECT COUNT(*) FROM data.DataContainerField f JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId
        WHERE c.Name = N'ScenarioMaintenanceRows' AND c.IsCurrent = 1 AND c.IsDeleted = 0 AND f.IsCurrent = 1 AND f.IsDeleted = 0) <> 2
    THROW 50002, N'the maintenance fixture container is missing, has no key or lacks a column', 1;
GO
