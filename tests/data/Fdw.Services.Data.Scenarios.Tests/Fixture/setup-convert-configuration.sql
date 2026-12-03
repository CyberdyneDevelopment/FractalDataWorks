-- FDW-8516 scenario fixture, step 2 of 2: declares KindConvLeft and KindConvRight under the scenario data store, in ConfigurationDb, each with the four columns
-- Id, K1, K2 and its own value column (LV, RV) and the Surrogate key on Id.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataStore=<data store> Path=<path> -i setup-convert-configuration.sql
--   The data store and its path must EXIST and reach the data database where setup-convert-data.sql ran; the path's name equals its schema there.
--   This script creates neither, and touches no connection. The scenario that is Federated reads KindConvRight through a second data store it makes through
--   the API, with the same container and columns, and deletes it.
-- Both are required and have no default. Idempotent. Restart the host after this script and after its teardown: container declarations are cached.
-- Written from the declaration pattern of setup-kinds-configuration.sql. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-convert-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
INSERT INTO data.DataContainer (Id, DataPathRowId, Name, TypeId, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), p.RowId, v.ContainerName, 'Table', 470168002, 1, 0
FROM (VALUES (N'$(DataStore)', N'$(Path)', N'KindConvLeft'), (N'$(DataStore)', N'$(Path)', N'KindConvRight')) v(StoreName, PathName, ContainerName)
JOIN data.DataStore s ON s.Name = v.StoreName AND s.IsCurrent = 1 AND s.IsDeleted = 0
JOIN data.DataPath p ON p.DataStoreConfigurationRowId = (SELECT RowId FROM data.DataStoreConfiguration WHERE DataStoreRowId = s.RowId AND IsCurrent = 1 AND IsDeleted = 0)
                    AND p.Name = v.PathName AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE NOT EXISTS (SELECT 1 FROM data.DataContainer x WHERE x.DataPathRowId = p.RowId AND x.Name = v.ContainerName AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'containers declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 2 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerField (Id, DataContainerRowId, Name, DataType, IsNullable, Ordinal, MaxLength, IsSystemProvided, FrameworkDataType, DatumTypeId, ClassificationId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, f.Name, f.DataType, f.IsNullable, f.Ordinal, f.MaxLength, 0, f.FrameworkDataType, 1336224043, 470168002, 1, 0
FROM data.DataContainer c
JOIN (VALUES
    (N'KindConvLeft',  N'Id', N'int',     0, 1, NULL, N'Int32'),  (N'KindConvLeft',  N'K1', N'int',     1, 2, NULL, N'Int32'),
    (N'KindConvLeft',  N'K2', N'varchar', 1, 3, 10,   N'String'), (N'KindConvLeft',  N'LV', N'varchar', 1, 4, 10,   N'String'),
    (N'KindConvRight', N'Id', N'int',     0, 1, NULL, N'Int32'),  (N'KindConvRight', N'K1', N'int',     1, 2, NULL, N'Int32'),
    (N'KindConvRight', N'K2', N'varchar', 1, 3, 10,   N'String'), (N'KindConvRight', N'RV', N'varchar', 1, 4, 10,   N'String')
) f(ContainerName, Name, DataType, IsNullable, Ordinal, MaxLength, FrameworkDataType) ON f.ContainerName = c.Name
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerField x WHERE x.DataContainerRowId = c.RowId AND x.Name = f.Name AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 8 on a first run, 0 on a second)';
GO
-- A container with no key is refused by every paged read, so each declares the Surrogate key on its Id.
INSERT INTO data.DataContainerKey (Id, DataContainerRowId, Name, TypeId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'PK_Scenario_' + c.Name, 'Surrogate', 1, 0
FROM data.DataContainer c
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKey k WHERE k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0);
PRINT 'keys declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 2 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerKeyField (Id, DataContainerFieldId, DataContainerKeyRowId, KeyType, Ordinal, IsCurrent, IsDeleted)
SELECT NEWID(), f.Id, k.RowId, 'Surrogate', 0, 1, 0
FROM data.DataContainer c
JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0
JOIN data.DataContainerField f ON f.DataContainerRowId = c.RowId AND f.Name = N'Id' AND f.IsCurrent = 1 AND f.IsDeleted = 0
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKeyField x WHERE x.DataContainerFieldId = f.Id AND x.DataContainerKeyRowId = k.RowId AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'key fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 2 on a first run, 0 on a second)';
GO
-- Stop rather than leave a container the routes will refuse: both must be declared, each with four fields and a key field.
IF (SELECT COUNT(*) FROM data.DataContainer c
    JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.IsCurrent = 1 AND k.IsDeleted = 0
    JOIN data.DataContainerKeyField kf ON kf.DataContainerKeyRowId = k.RowId AND kf.IsCurrent = 1 AND kf.IsDeleted = 0
    WHERE c.Name IN (N'KindConvLeft', N'KindConvRight') AND c.IsCurrent = 1 AND c.IsDeleted = 0) < 2
    OR (SELECT COUNT(*) FROM data.DataContainerField f JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId
        WHERE c.Name IN (N'KindConvLeft', N'KindConvRight') AND c.IsCurrent = 1 AND c.IsDeleted = 0 AND f.IsCurrent = 1 AND f.IsDeleted = 0) < 8
    THROW 50002, N'a converted data set fixture container is missing, has no key or lacks a column', 1;
GO
