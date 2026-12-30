-- FDW-8007 scenario fixture: removes the three tables setup-kinds-data.sql created, in the DATA database. The schemas are left in place.
-- Run:  sqlcmd -S <server> -d <data database> -b -I -v Schema=<schema> -i teardown-kinds-data.sql
-- NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devDataDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devDataDb' THROW 50001, N'teardown-kinds-data.sql runs only on devDataDb', 1;
GO
DROP TABLE IF EXISTS [$(Schema)].KindOrders;
DROP TABLE IF EXISTS [$(Schema)].KindCustomers;
DROP TABLE IF EXISTS [$(Schema)].KindRegions;
DROP TABLE IF EXISTS [$(Schema)].KindClosed;
GO
