-- FDW-8516 scenario fixture, step 1 of 2: the two tables of ConvertedDataSetRows.feature, in the DATA database the data stores point at (not ConfigurationDb).
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> DatabaseUser=<principal> -i setup-convert-data.sql
--   Schema        the schema that is the data path's name under the scenario data store. Both tables are made in it: KindConvRight is read through a second
--                 data store over the same connection, which the scenarios create through the API.
--   DatabaseUser  the database principal the host's connection to the data store signs in as. Granted read on these tables only.
-- All are required and have no default. Idempotent: a second run changes nothing. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'setup-convert-data.sql runs only on devDataDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'$(Schema)') IS NULL EXEC (N'CREATE SCHEMA [$(Schema)]');
GO
-- ConvertedDataSetRows.feature states the rows: a join of the two tables on (K1, K2) answers the left rows 1 and 5 with the right rows 1 and 4 (row 4's K2 is
-- null, so it never matches); the right row 5's K2 is null for the same reason.
IF OBJECT_ID(N'[$(Schema)].KindConvLeft', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindConvLeft (Id INT NOT NULL CONSTRAINT PK_ScenarioKindConvLeft PRIMARY KEY, K1 INT NULL, K2 VARCHAR(10) NULL, LV VARCHAR(10) NULL);
    INSERT INTO [$(Schema)].KindConvLeft (Id, K1, K2, LV) VALUES (1, 1, 'a', 'L1a'), (2, 1, 'b', 'L1b'), (3, 2, 'a', 'L2a'), (4, 3, NULL, 'L3n'), (5, 4, 'd', 'L4d');
END
GO
IF OBJECT_ID(N'[$(Schema)].KindConvRight', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindConvRight (Id INT NOT NULL CONSTRAINT PK_ScenarioKindConvRight PRIMARY KEY, K1 INT NULL, K2 VARCHAR(10) NULL, RV VARCHAR(10) NULL);
    INSERT INTO [$(Schema)].KindConvRight (Id, K1, K2, RV) VALUES (1, 1, 'a', 'R1a'), (2, 1, 'c', 'R1c'), (3, 2, 'b', 'R2b'), (4, 4, 'd', 'R4d'), (5, 5, NULL, 'R5n');
END
GO
GRANT SELECT ON [$(Schema)].KindConvLeft TO [$(DatabaseUser)];
GRANT SELECT ON [$(Schema)].KindConvRight TO [$(DatabaseUser)];
GO
