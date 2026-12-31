-- FDW-8007 scenario fixture, step 1 of 2: the four containers' tables, in the DATA database the two data stores point at (not ConfigurationDb).
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> DatabaseUser=<principal> -i setup-kinds-data.sql
--   Schema        the schema that is the data path's name under the scenario data store. All four tables are made in it: KindRegions is read through a
--                 second data store over the same connection, which the scenarios create through the API.
--   DatabaseUser  the database principal the host's connection to the data store signs in as. Granted read on these tables only.
-- All are required and have no default. Idempotent: a second run changes nothing. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'setup-kinds-data.sql runs only on devDataDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'$(Schema)') IS NULL EXEC (N'CREATE SCHEMA [$(Schema)]');
GO
-- DataSetKinds.feature states the row counts: a join of orders and customers answers 2, their union 5, a union of orders and regions 4, orders 3.
IF OBJECT_ID(N'[$(Schema)].KindOrders', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindOrders (Id INT NOT NULL CONSTRAINT PK_ScenarioKindOrders PRIMARY KEY);
    INSERT INTO [$(Schema)].KindOrders (Id) VALUES (1), (2), (3);
END
GO
IF OBJECT_ID(N'[$(Schema)].KindCustomers', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindCustomers (Id INT NOT NULL CONSTRAINT PK_ScenarioKindCustomers PRIMARY KEY);
    INSERT INTO [$(Schema)].KindCustomers (Id) VALUES (1), (2);
END
GO
IF OBJECT_ID(N'[$(Schema)].KindRegions', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindRegions (Id INT NOT NULL CONSTRAINT PK_ScenarioKindRegions PRIMARY KEY);
    INSERT INTO [$(Schema)].KindRegions (Id) VALUES (7);
END
GO
IF OBJECT_ID(N'[$(Schema)].KindClosed', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindClosed (Id INT NOT NULL CONSTRAINT PK_ScenarioKindClosed PRIMARY KEY);
    INSERT INTO [$(Schema)].KindClosed (Id) VALUES (9);
END
GO
GRANT SELECT ON [$(Schema)].KindOrders TO [$(DatabaseUser)];
GRANT SELECT ON [$(Schema)].KindCustomers TO [$(DatabaseUser)];
GRANT SELECT ON [$(Schema)].KindRegions TO [$(DatabaseUser)];
GRANT SELECT ON [$(Schema)].KindClosed TO [$(DatabaseUser)];
GO
