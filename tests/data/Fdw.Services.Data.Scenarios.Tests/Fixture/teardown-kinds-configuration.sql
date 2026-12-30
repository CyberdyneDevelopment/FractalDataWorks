-- FDW-8007 scenario fixture: removes the three container declarations, their keys and their fields, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -i teardown-kinds-configuration.sql
-- Deletes only the containers KindOrders, KindCustomers and KindClosed; the data store a scenario creates for KindRegions it deletes itself. Restart the host afterwards.
-- NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-kinds-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DELETE kf
FROM data.DataContainerKeyField kf
JOIN data.DataContainerKey k ON k.RowId = kf.DataContainerKeyRowId
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed');
DELETE k
FROM data.DataContainerKey k
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed');
DELETE f
FROM data.DataContainerField f
JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId
WHERE c.Name IN (N'KindOrders', N'KindCustomers', N'KindClosed');
DELETE FROM data.DataContainer WHERE Name IN (N'KindOrders', N'KindCustomers', N'KindClosed');
PRINT 'containers removed: ' + CAST(@@ROWCOUNT AS VARCHAR(10));
GO
