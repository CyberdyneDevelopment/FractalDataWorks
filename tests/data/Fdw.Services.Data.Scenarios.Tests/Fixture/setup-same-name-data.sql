-- FDW-8945 scenario fixture: the tables of SameNamedContainerReads.feature, in the DATA database the data stores point at (not ConfigurationDb).
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> SchemaTwo=<second schema> DatabaseUser=<principal> -i setup-same-name-data.sql
--   Schema        the schema that is the data path's name under the scenario data store. Holds KindSameRef and KindSamePrice.
--   SchemaTwo     a second schema. Holds a table of its own named KindSameRef, with other rows: two paths of one store hold a container of one name.
--   DatabaseUser  the database principal the host's connection to the data store signs in as. Granted read on these tables only.
-- All are required and have no default. Idempotent: a second run changes nothing. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'setup-same-name-data.sql runs only on devDataDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF SCHEMA_ID(N'$(Schema)') IS NULL EXEC (N'CREATE SCHEMA [$(Schema)]');
IF SCHEMA_ID(N'$(SchemaTwo)') IS NULL EXEC (N'CREATE SCHEMA [$(SchemaTwo)]');
GO
-- SameNamedContainerReads.feature states the rows: KindSamePrice 1 and 2 point at KindSameRef 1 and 2, whose symbol is ONE and TWO in the first schema and UNO and DOS in the
-- second (which also holds a third row, TRES).
IF OBJECT_ID(N'[$(Schema)].KindSameRef', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindSameRef (Id INT NOT NULL CONSTRAINT PK_ScenarioKindSameRefOne PRIMARY KEY, Symbol VARCHAR(10) NOT NULL);
    INSERT INTO [$(Schema)].KindSameRef (Id, Symbol) VALUES (1, 'ONE'), (2, 'TWO');
END
GO
IF OBJECT_ID(N'[$(Schema)].KindSamePrice', N'U') IS NULL
BEGIN
    CREATE TABLE [$(Schema)].KindSamePrice (Id INT NOT NULL CONSTRAINT PK_ScenarioKindSamePrice PRIMARY KEY, RefId INT NOT NULL, Price INT NOT NULL);
    INSERT INTO [$(Schema)].KindSamePrice (Id, RefId, Price) VALUES (1, 1, 100), (2, 2, 200);
END
GO
IF OBJECT_ID(N'[$(SchemaTwo)].KindSameRef', N'U') IS NULL
BEGIN
    CREATE TABLE [$(SchemaTwo)].KindSameRef (Id INT NOT NULL CONSTRAINT PK_ScenarioKindSameRefTwo PRIMARY KEY, Symbol VARCHAR(10) NOT NULL);
    INSERT INTO [$(SchemaTwo)].KindSameRef (Id, Symbol) VALUES (1, 'UNO'), (2, 'DOS'), (3, 'TRES');
END
GO
GRANT SELECT ON [$(Schema)].KindSameRef TO [$(DatabaseUser)];
GRANT SELECT ON [$(Schema)].KindSamePrice TO [$(DatabaseUser)];
GRANT SELECT ON [$(SchemaTwo)].KindSameRef TO [$(DatabaseUser)];
GO
