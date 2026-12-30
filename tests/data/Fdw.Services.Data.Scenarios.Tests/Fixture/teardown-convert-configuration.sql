-- FDW-8516 scenario fixture: removes the two container declarations, their keys and their fields, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -i teardown-convert-configuration.sql
-- Deletes only the containers KindConvLeft and KindConvRight; the data store a scenario creates for the Federated read it deletes itself. Restart the host afterwards.
-- NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-convert-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DELETE kf
FROM data.DataContainerKeyField kf
JOIN data.DataContainerKey k ON k.RowId = kf.DataContainerKeyRowId
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight');
DELETE k
FROM data.DataContainerKey k
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight');
DELETE f
FROM data.DataContainerField f
JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId
WHERE c.Name IN (N'KindConvLeft', N'KindConvRight');
DELETE FROM data.DataContainer WHERE Name IN (N'KindConvLeft', N'KindConvRight');
PRINT 'containers removed: ' + CAST(@@ROWCOUNT AS VARCHAR(10));
GO
