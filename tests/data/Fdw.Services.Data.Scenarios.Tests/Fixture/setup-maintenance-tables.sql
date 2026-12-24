-- FDW-10373 scenario fixture, step 1 of 3: the two tables that MaintenanceOnASchedule.feature purges, in the platform's configuration database (the store the hosts declare as PlatformConfiguration).
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -i setup-maintenance-tables.sql
--   The hosts' own sign-in must be able to delete from both tables and to update their statistics. A db_owner member may, as the service accounts are; this script grants nothing.
-- Each table holds five rows of 400 days ago and two of now. A second run puts the rows back, because a scenario deletes the old ones.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-maintenance-tables.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'scenario') IS NULL EXEC (N'CREATE SCHEMA scenario');
GO
IF OBJECT_ID(N'scenario.MaintenanceGlobal', N'U') IS NULL
    CREATE TABLE scenario.MaintenanceGlobal
        (Id INT NOT NULL CONSTRAINT PK_ScenarioMaintenanceGlobal PRIMARY KEY, RowKind NVARCHAR(40) NOT NULL, WrittenAt DATETIMEOFFSET NOT NULL);
IF OBJECT_ID(N'scenario.MaintenanceTenant', N'U') IS NULL
    CREATE TABLE scenario.MaintenanceTenant
        (Id INT NOT NULL CONSTRAINT PK_ScenarioMaintenanceTenant PRIMARY KEY, RowKind NVARCHAR(40) NOT NULL, WrittenAt DATETIMEOFFSET NOT NULL);
GO
DELETE FROM scenario.MaintenanceGlobal;
DELETE FROM scenario.MaintenanceTenant;
INSERT INTO scenario.MaintenanceGlobal (Id, RowKind, WrittenAt)
SELECT v.Id, CASE WHEN v.Id <= 5 THEN N'global old' ELSE N'global new' END, DATEADD(DAY, CASE WHEN v.Id <= 5 THEN -400 ELSE 0 END, SYSDATETIMEOFFSET())
FROM (VALUES (1), (2), (3), (4), (5), (6), (7)) v(Id);
INSERT INTO scenario.MaintenanceTenant (Id, RowKind, WrittenAt)
SELECT v.Id, CASE WHEN v.Id <= 105 THEN N'tenant old' ELSE N'tenant new' END, DATEADD(DAY, CASE WHEN v.Id <= 105 THEN -400 ELSE 0 END, SYSDATETIMEOFFSET())
FROM (VALUES (101), (102), (103), (104), (105), (106), (107)) v(Id);
GO
IF (SELECT COUNT(*) FROM scenario.MaintenanceGlobal) <> 7 OR (SELECT COUNT(*) FROM scenario.MaintenanceTenant) <> 7
    THROW 50002, N'a maintenance fixture table does not hold its seven rows', 1;
GO
