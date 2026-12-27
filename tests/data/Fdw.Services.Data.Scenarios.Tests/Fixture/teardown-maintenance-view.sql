-- FDW-10373 scenario fixture: removes what setup-maintenance-view.sql created: the two triggers in devConfigurationDb, then the table in the DATA database. The schema is left in place.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> -i teardown-maintenance-view.sql
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'teardown-maintenance-view.sql runs only on devDataDb', 1;
GO
EXEC devConfigurationDb.sys.sp_executesql N'DROP TRIGGER IF EXISTS scenario.MaintenanceGlobalRows; DROP TRIGGER IF EXISTS scenario.MaintenanceTenantRows;';
GO
IF OBJECT_ID(N'[$(Schema)].ScenarioMaintenanceRows', N'V') IS NOT NULL DROP VIEW [$(Schema)].ScenarioMaintenanceRows;
DROP TABLE IF EXISTS [$(Schema)].ScenarioMaintenanceRows;
GO
