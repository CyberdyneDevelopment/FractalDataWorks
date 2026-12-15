-- FDW-8144 scenario fixture: declares the containers SearchOwn, SearchParts and SearchBare under the scenario data store and gives the first two a
-- description, in ConfigurationDb. No route sets a container's description, so the container list scenarios need these rows.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataStore=<data store> Path=<path> -i setup-search-containers.sql
--   The data store and its path must EXIST. The containers are declarations only: no scenario reads rows through them, so no data table is made.
--   SearchOwn: "The qfixtureown ledger", one part. SearchParts: "qfixturehead filler qfixtureone qfixturetwo qfixturetail", two parts, the first
--   ending after "qfixtureone ". SearchBare: no description. The descriptions are written in the language the server setting DescriptionLanguage states.
-- Both are required and have no default. Idempotent. Restart the host after this script and after its teardown: container declarations and
-- description reads are cached. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-search-containers.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
INSERT INTO data.DataContainer (Id, DataPathRowId, Name, TypeId, ClassificationId, TenantId, IsCurrent, IsDeleted)
SELECT NEWID(), p.RowId, v.ContainerName, 'Table', 470168002, p.TenantId, 1, 0
FROM (VALUES (N'SearchOwn'), (N'SearchParts'), (N'SearchBare')) v(ContainerName)
JOIN data.DataStore s ON s.Name = N'$(DataStore)' AND s.IsCurrent = 1 AND s.IsDeleted = 0
JOIN data.DataPath p ON p.DataStoreConfigurationRowId = (SELECT RowId FROM data.DataStoreConfiguration WHERE DataStoreRowId = s.RowId AND IsCurrent = 1 AND IsDeleted = 0)
                    AND p.Name = N'$(Path)' AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE NOT EXISTS (SELECT 1 FROM data.DataContainer x WHERE x.DataPathRowId = p.RowId AND x.Name = v.ContainerName AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'containers declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerField (Id, DataContainerRowId, Name, DataType, IsNullable, Ordinal, MaxLength, IsSystemProvided, FrameworkDataType, DatumTypeId, ClassificationId, TenantId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'Id', N'int', 0, 1, NULL, 0, N'Int32', 1336224043, 470168002, c.TenantId, 1, 0
FROM data.DataContainer c
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerField x WHERE x.DataContainerRowId = c.RowId AND x.Name = N'Id' AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
-- A container with no key is refused when its store is composed for a paged read, so each declares the Surrogate key on its Id.
INSERT INTO data.DataContainerKey (Id, DataContainerRowId, Name, TypeId, TenantId, IsCurrent, IsDeleted)
SELECT NEWID(), c.RowId, N'PK_Scenario_' + c.Name, 'Surrogate', c.TenantId, 1, 0
FROM data.DataContainer c
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKey k WHERE k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0);
PRINT 'keys declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
INSERT INTO data.DataContainerKeyField (Id, DataContainerFieldId, DataContainerKeyRowId, KeyType, Ordinal, TenantId, IsCurrent, IsDeleted)
SELECT NEWID(), f.Id, k.RowId, 'Surrogate', 0, c.TenantId, 1, 0
FROM data.DataContainer c
JOIN data.DataContainerKey k ON k.DataContainerRowId = c.RowId AND k.Name = N'PK_Scenario_' + c.Name AND k.IsCurrent = 1 AND k.IsDeleted = 0
JOIN data.DataContainerField f ON f.DataContainerRowId = c.RowId AND f.Name = N'Id' AND f.IsCurrent = 1 AND f.IsDeleted = 0
WHERE c.Name IN (N'SearchOwn', N'SearchParts', N'SearchBare') AND c.IsCurrent = 1 AND c.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM data.DataContainerKeyField x WHERE x.DataContainerFieldId = f.Id AND x.DataContainerKeyRowId = k.RowId AND x.IsCurrent = 1 AND x.IsDeleted = 0);
PRINT 'key fields declared: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
GO
-- The descriptions, written the way the data store provider writes them: a domain row with the text of its part, owned by the data store, and the text row.
DECLARE @Language VARCHAR(35) =
(
    SELECT TOP (1) c.SettingValue
    FROM settings.ServerSetting s
    JOIN settings.ServerSettingConfiguration c ON c.ServerSettingRowId = s.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
    WHERE s.[Name] = 'DescriptionLanguage' AND s.IsCurrent = 1 AND s.IsDeleted = 0
);
IF @Language IS NULL OR LTRIM(RTRIM(@Language)) = ''
    THROW 50002, N'The server setting DescriptionLanguage states no language, so the fixture descriptions cannot be written', 1;

CREATE TABLE #Part
(
    ContainerName VARCHAR(200) COLLATE DATABASE_DEFAULT NOT NULL,
    Ordinal       INT NOT NULL,
    [Text]        VARCHAR(200) COLLATE DATABASE_DEFAULT NOT NULL
);
INSERT INTO #Part (ContainerName, Ordinal, [Text]) VALUES
    ('SearchOwn',   1, 'The qfixtureown ledger'),
    ('SearchParts', 1, 'qfixturehead filler qfixtureone '),
    ('SearchParts', 2, 'qfixturetwo qfixturetail');

INSERT INTO catalog.Description
    (Id, [Name], Domain, Implementation, DescriptionType, DescriptionSubType, ThingId, Language, Ordinal, ThingName, OwnerName, OwnerId, [Text], TenantId, VisibilityGroupId)
SELECT NEWID(), CONCAT('DataContainer/Text/', LOWER(CONVERT(VARCHAR(36), c.Id)), '/', @Language, '/', p.Ordinal), 'Description', 'Description',
       'DataContainer', 'Text', c.Id, @Language, p.Ordinal, c.[Name], s.[Name], s.Id, p.[Text], c.TenantId, c.VisibilityGroupId
FROM #Part p
JOIN data.DataStore s ON s.Name = N'$(DataStore)' AND s.IsCurrent = 1 AND s.IsDeleted = 0
JOIN data.DataStoreConfiguration sc ON sc.DataStoreRowId = s.RowId AND sc.IsCurrent = 1 AND sc.IsDeleted = 0
JOIN data.DataPath path ON path.DataStoreConfigurationRowId = sc.RowId AND path.Name = N'$(Path)' AND path.IsCurrent = 1 AND path.IsDeleted = 0
JOIN data.DataContainer c ON c.DataPathRowId = path.RowId AND c.[Name] = p.ContainerName AND c.IsCurrent = 1 AND c.IsDeleted = 0
WHERE NOT EXISTS (SELECT 1 FROM catalog.Description x
                  WHERE x.DescriptionType = 'DataContainer' AND x.ThingId = c.Id AND x.Language = @Language AND x.Ordinal = p.Ordinal AND x.IsDeleted = 0);
PRINT 'description parts written: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';

INSERT INTO catalog.DescriptionConfiguration (DescriptionRowId, [Text], TenantId, VisibilityGroupId)
SELECT d.RowId, d.[Text], d.TenantId, d.VisibilityGroupId
FROM catalog.Description d
WHERE d.DescriptionType = 'DataContainer' AND d.ThingName IN ('SearchOwn', 'SearchParts') AND d.IsCurrent = 1 AND d.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM catalog.DescriptionConfiguration i WHERE i.DescriptionRowId = d.RowId AND i.IsCurrent = 1 AND i.IsDeleted = 0);
PRINT 'text rows written: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' (expect 3 on a first run, 0 on a second)';
DROP TABLE #Part;
GO
IF (SELECT COUNT(*) FROM catalog.Description
    WHERE DescriptionType = 'DataContainer' AND ThingName IN ('SearchOwn', 'SearchParts') AND IsCurrent = 1 AND IsDeleted = 0) <> 3
    THROW 50003, N'Three current description parts of the fixture containers were expected', 1;
GO
