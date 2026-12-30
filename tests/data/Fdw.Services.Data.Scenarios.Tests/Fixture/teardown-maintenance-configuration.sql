-- FDW-10373 scenario fixture: removes the container that setup-maintenance-configuration.sql declared, and the two tables of setup-maintenance-tables.sql, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -i teardown-maintenance-configuration.sql   (after teardown-maintenance-view.sql). Restart the host afterwards.
-- The schema scenario is left in place. Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-maintenance-configuration.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DELETE kf
FROM data.DataContainerKeyField kf
JOIN data.DataContainerKey k ON k.RowId = kf.DataContainerKeyRowId
JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId
WHERE c.Name = N'ScenarioMaintenanceRows';
DELETE k FROM data.DataContainerKey k JOIN data.DataContainer c ON c.RowId = k.DataContainerRowId WHERE c.Name = N'ScenarioMaintenanceRows';
DELETE f FROM data.DataContainerField f JOIN data.DataContainer c ON c.RowId = f.DataContainerRowId WHERE c.Name = N'ScenarioMaintenanceRows';
DELETE FROM data.DataContainer WHERE Name = N'ScenarioMaintenanceRows';
PRINT 'containers removed: ' + CAST(@@ROWCOUNT AS VARCHAR(10));
GO
DROP TABLE IF EXISTS scenario.MaintenanceGlobal;
DROP TABLE IF EXISTS scenario.MaintenanceTenant;
GO
