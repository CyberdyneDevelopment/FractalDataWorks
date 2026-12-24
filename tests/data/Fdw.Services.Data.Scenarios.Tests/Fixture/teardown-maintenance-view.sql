-- FDW-10373 scenario fixture: removes the view setup-maintenance-view.sql created, in the DATA database. The schema is left in place.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> -i teardown-maintenance-view.sql
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'teardown-maintenance-view.sql runs only on devDataDb', 1;
GO
DROP VIEW IF EXISTS [$(Schema)].ScenarioMaintenanceRows;
GO
