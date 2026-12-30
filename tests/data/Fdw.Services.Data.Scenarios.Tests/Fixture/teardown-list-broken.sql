-- FDW-8145 scenario fixture teardown: numbers the part setup-list-broken.sql renumbered 1 again, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<type> Thing=<name of the thing> -i teardown-list-broken.sql
-- Required, with no default. Restart the host afterwards, then delete the thing through the API if the fixture made it. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-list-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF (SELECT COUNT(*) FROM catalog.Description WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0) <> 1
    THROW 50002, N'The thing must have exactly one current description part, the one the setup renumbered', 1;
UPDATE catalog.Description SET Ordinal = 1
WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND Ordinal = 2 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 2 of exactly one current description was expected', 1;
PRINT 'the part is numbered 1 again';
GO
