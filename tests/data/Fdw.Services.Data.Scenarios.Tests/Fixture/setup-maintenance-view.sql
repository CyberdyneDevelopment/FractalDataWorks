-- FDW-10373 scenario fixture, step 2 of 3: a view of both maintenance tables, in the DATA database. No route reads a table of a store that a host declares, so the scenarios
-- count the rows that are left through this view.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> DatabaseUser=<principal> -i setup-maintenance-view.sql
--   Schema        the schema that is the data path's name under the scenario data store.
--   DatabaseUser  the database principal that the host's connection to the data store signs in as. Granted read on the view. Its sign-in must also read the two tables in devConfigurationDb.
-- Both are required and have no default. Run after setup-maintenance-tables.sql, on the same server. Idempotent.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'setup-maintenance-view.sql runs only on devDataDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'$(Schema)') IS NULL EXEC (N'CREATE SCHEMA [$(Schema)]');
GO
CREATE OR ALTER VIEW [$(Schema)].ScenarioMaintenanceRows
AS
SELECT Id, RowKind FROM devConfigurationDb.scenario.MaintenanceGlobal
UNION ALL
SELECT Id, RowKind FROM devConfigurationDb.scenario.MaintenanceTenant;
GO
GRANT SELECT ON [$(Schema)].ScenarioMaintenanceRows TO [$(DatabaseUser)];
GO
IF (SELECT COUNT(*) FROM [$(Schema)].ScenarioMaintenanceRows) <> 14 THROW 50002, N'the maintenance fixture view does not show fourteen rows', 1;
GO
