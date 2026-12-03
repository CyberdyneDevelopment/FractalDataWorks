-- FDW-8516 scenario fixture: removes the two tables setup-convert-data.sql created, in the DATA database. The schema is left in place.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> -i teardown-convert-data.sql
-- NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'teardown-convert-data.sql runs only on devDataDb', 1;
GO
DROP TABLE IF EXISTS [$(Schema)].KindConvLeft;
DROP TABLE IF EXISTS [$(Schema)].KindConvRight;
GO
