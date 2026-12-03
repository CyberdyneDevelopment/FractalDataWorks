-- FDW-8294 scenario fixture teardown: puts back the implementation row setup-member-without-implementation.sql took out of use, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DomainTable=<table> ImplementationTable=<table> LinkColumn=<column> Thing=<name> -i teardown-member-without-implementation.sql
-- Required, with no default. Restart the host afterwards. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-member-without-implementation.sql runs only on devConfigurationDb', 1;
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
IF EXISTS (SELECT 1 FROM $(ImplementationTable) WHERE $(LinkColumn) = @rowId AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50004, N'The implementation row is already in use', 1;
UPDATE $(ImplementationTable) SET IsDeleted = 0 WHERE $(LinkColumn) = @rowId AND IsCurrent = 1 AND IsDeleted = 1;
IF @@ROWCOUNT <> 1 THROW 50005, N'Exactly one implementation row taken out of use was expected', 1;
PRINT 'implementation row put back';
GO
