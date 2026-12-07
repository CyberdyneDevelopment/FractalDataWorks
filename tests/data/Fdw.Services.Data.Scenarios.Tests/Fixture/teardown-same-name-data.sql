-- FDW-8945 scenario fixture: removes the three tables setup-same-name-data.sql created, in the DATA database. The schemas are left in place.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> SchemaTwo=<second schema> -i teardown-same-name-data.sql
-- NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'teardown-same-name-data.sql runs only on devDataDb', 1;
GO
DROP TABLE IF EXISTS [$(Schema)].KindSameRef;
DROP TABLE IF EXISTS [$(Schema)].KindSamePrice;
DROP TABLE IF EXISTS [$(SchemaTwo)].KindSameRef;
GO
