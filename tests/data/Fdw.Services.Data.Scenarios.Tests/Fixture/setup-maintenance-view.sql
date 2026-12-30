-- FDW-10373 scenario fixture, step 2 of 3: the table ScenarioMaintenanceRows in the DATA database, and a trigger on each maintenance table that keeps it equal to them.
-- The scenarios count the rows that are left in this table: no route reads a table of a store that a host declares, and a view over another database is refused (FDW-10829).
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> DatabaseUser=<principal> -i setup-maintenance-view.sql
--   Schema        the schema that is the data path's name under the scenario data store.
--   DatabaseUser  the database principal that the host's connection to the data store signs in as. Granted read on the table.
-- Both are required and have no default. Run after setup-maintenance-tables.sql, on the same server. Idempotent. A view of the same name, from an earlier version, is removed.
-- A trigger runs in the transaction and with the login of the statement that changes a maintenance table, so that login must be able to write here (a db_owner member may).
-- If the trigger fails, the statement fails and its rows come back: a delete cannot happen without showing here.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'setup-maintenance-view.sql runs only on devDataDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'$(Schema)') IS NULL EXEC (N'CREATE SCHEMA [$(Schema)]');
GO
IF OBJECT_ID(N'[$(Schema)].ScenarioMaintenanceRows', N'V') IS NOT NULL DROP VIEW [$(Schema)].ScenarioMaintenanceRows;
IF OBJECT_ID(N'[$(Schema)].ScenarioMaintenanceRows', N'U') IS NULL
    CREATE TABLE [$(Schema)].ScenarioMaintenanceRows
        (Id INT NOT NULL CONSTRAINT PK_ScenarioMaintenanceRows PRIMARY KEY, RowKind NVARCHAR(40) NOT NULL);
GO
GRANT SELECT ON [$(Schema)].ScenarioMaintenanceRows TO [$(DatabaseUser)];
GO
-- The Ids of the two tables do not overlap, so one body serves both.
EXEC devConfigurationDb.sys.sp_executesql N'CREATE OR ALTER TRIGGER scenario.MaintenanceGlobalRows ON scenario.MaintenanceGlobal AFTER INSERT, UPDATE, DELETE
AS
SET NOCOUNT ON;
DELETE r FROM devDataDb.[$(Schema)].ScenarioMaintenanceRows r JOIN deleted d ON d.Id = r.Id;
INSERT INTO devDataDb.[$(Schema)].ScenarioMaintenanceRows (Id, RowKind) SELECT Id, RowKind FROM inserted;';
EXEC devConfigurationDb.sys.sp_executesql N'CREATE OR ALTER TRIGGER scenario.MaintenanceTenantRows ON scenario.MaintenanceTenant AFTER INSERT, UPDATE, DELETE
AS
SET NOCOUNT ON;
DELETE r FROM devDataDb.[$(Schema)].ScenarioMaintenanceRows r JOIN deleted d ON d.Id = r.Id;
INSERT INTO devDataDb.[$(Schema)].ScenarioMaintenanceRows (Id, RowKind) SELECT Id, RowKind FROM inserted;';
GO
-- The rows that were there before the triggers.
DELETE FROM [$(Schema)].ScenarioMaintenanceRows;
INSERT INTO [$(Schema)].ScenarioMaintenanceRows (Id, RowKind)
SELECT Id, RowKind FROM devConfigurationDb.scenario.MaintenanceGlobal
UNION ALL
SELECT Id, RowKind FROM devConfigurationDb.scenario.MaintenanceTenant;
GO
IF (SELECT COUNT(*) FROM [$(Schema)].ScenarioMaintenanceRows) <> 14 THROW 50002, N'the maintenance fixture table does not show fourteen rows', 1;
GO
-- A delete in each table must show here. It is rolled back.
DECLARE @left INT;
BEGIN TRANSACTION;
DELETE FROM devConfigurationDb.scenario.MaintenanceGlobal WHERE Id = 1;
DELETE FROM devConfigurationDb.scenario.MaintenanceTenant WHERE Id = 101;
SELECT @left = COUNT(*) FROM [$(Schema)].ScenarioMaintenanceRows WHERE Id NOT IN (1, 101);
IF EXISTS (SELECT 1 FROM [$(Schema)].ScenarioMaintenanceRows WHERE Id IN (1, 101)) SET @left = NULL;
ROLLBACK TRANSACTION;
IF @left IS NULL OR @left <> 12 THROW 50003, N'a delete in a maintenance table does not show in the maintenance fixture table', 1;
GO
