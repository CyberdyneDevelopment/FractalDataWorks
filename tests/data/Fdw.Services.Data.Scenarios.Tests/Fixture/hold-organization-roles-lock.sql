-- FDW-8484 scenario fixture: holds tenant.OrganizationRoleConfiguration so that no read of it can finish, which is how a table that cannot be read looks to a host.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v Hold=00:03:00 -i hold-organization-roles-lock.sql &
--   It adds a column inside a transaction, waits, and rolls the transaction back: nothing is changed, also when the script is stopped. A read waits on the
--   table's schema lock until the host's command times out (MSSQL-111010, HTTP 504). Restart the host first, start this script, then run the scenario tagged
--   @unavailable-store with FDW_SCENARIO_ORGANIZATION_ROLES_HELD set. Hold must be longer than the host's command timeout plus the scenario.
-- Required, with no default. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'hold-organization-roles-lock.sql runs only on devConfigurationDb', 1;
GO
BEGIN TRANSACTION;
ALTER TABLE tenant.OrganizationRoleConfiguration ADD FixtureHeld INT NULL;
RAISERROR(N'tenant.OrganizationRoleConfiguration is held for $(Hold)', 0, 1) WITH NOWAIT;
WAITFOR DELAY '$(Hold)';
ROLLBACK TRANSACTION;
PRINT 'tenant.OrganizationRoleConfiguration is released; nothing was changed';
GO
