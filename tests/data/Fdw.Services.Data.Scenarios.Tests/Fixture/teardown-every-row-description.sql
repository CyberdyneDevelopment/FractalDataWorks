-- FDW-8147 scenario fixture: removes the description setup-every-row-description.sql wrote, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<type> ThingId=<id> Language=<language> -i teardown-every-row-description.sql
-- Required, with no default. Restart the host after it: description reads are cached. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-every-row-description.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DELETE FROM catalog.Description
WHERE DescriptionType = '$(DescriptionType)' AND ThingId = '$(ThingId)' AND Language = '$(Language)' AND IsCurrent = 1 AND IsDeleted = 0 AND Ordinal = 1;
IF @@ROWCOUNT <> 1 THROW 50002, N'Exactly one description row was expected to be removed', 1;
PRINT 'removed';
GO
