-- FDW-8294 scenario fixture: takes the implementation row of ONE workspace, connection or data set out of use, so the thing is current with no implementation row, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DomainTable=<table> ImplementationTable=<table> LinkColumn=<column> Thing=<name> -i setup-member-without-implementation.sql
--   DomainTable is workspace.Workspace, conn.Connection or data.DataSet (FDW-8332); ImplementationTable is the thing's own table (workspace.WorkspaceConfiguration,
--   the table of the data set's kind, such as data.SimpleDataSetConfiguration, or the table of the
--   connection's type, such as conn.MsSqlConnectionConfiguration). The thing must EXIST, made through the API, with exactly one current implementation row.
--   LinkColumn is the column of ImplementationTable that holds the domain row's RowId: WorkspaceRowId (workspace.WorkspaceConfiguration), ConnectionRowId (every
--   connection type's table, such as conn.HttpConnectionConfiguration) or DataSetRowId (every data set kind's table, such as data.SimpleDataSetConfiguration).
--   The script marks that row deleted; teardown-member-without-implementation.sql puts it back.
-- Required, with no default. Restart the host after this script and after its teardown: reads are cached. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-member-without-implementation.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF N'$(DomainTable)' NOT IN (N'workspace.Workspace', N'conn.Connection', N'data.DataSet')
    THROW 50002, N'DomainTable is workspace.Workspace, conn.Connection or data.DataSet', 1;
DECLARE @id UNIQUEIDENTIFIER = (SELECT Id FROM $(DomainTable) WHERE Name = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0);
IF @id IS NULL THROW 50003, N'No current row of that name in the domain table', 1;
-- The implementation row is found through the column its table declares to the domain table, as the domain row's RowId (FDW-8483): not by Id, which only
-- workspace.WorkspaceConfiguration carries. The column is stated, never worked out from a table's name.
DECLARE @rowId INT = (SELECT RowId FROM $(DomainTable) WHERE Name = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0);
UPDATE $(ImplementationTable) SET IsDeleted = 1 WHERE $(LinkColumn) = @rowId AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50004, N'Exactly one current implementation row was expected', 1;
PRINT 'implementation row of ' + CAST(@id AS NVARCHAR(36)) + ' taken out of use; set its FDW_SCENARIO_DAMAGED_*_ID to this id';
GO
