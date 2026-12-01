-- FDW-8145 scenario fixture teardown: puts the two parts setup-list-two-parts.sql made back into one, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<type> Thing=<name of the thing> -i teardown-list-two-parts.sql
-- Required, with no default. Restart the host afterwards, then delete the thing through the API if the fixture made it. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-list-two-parts.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF (SELECT COUNT(*) FROM catalog.Description WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0) <> 2
    THROW 50002, N'The thing must have exactly the two current parts the setup made', 1;
BEGIN TRANSACTION;
UPDATE first SET [Text] = first.[Text] + second.[Text]
FROM catalog.Description first
JOIN catalog.Description second
  ON second.DescriptionType = first.DescriptionType AND second.ThingId = first.ThingId AND second.Language = first.Language
 AND second.DescriptionSubType = first.DescriptionSubType AND second.Ordinal = 2 AND second.IsCurrent = 1 AND second.IsDeleted = 0
WHERE first.DescriptionType = '$(DescriptionType)' AND first.ThingName = N'$(Thing)' AND first.Ordinal = 1 AND first.IsCurrent = 1 AND first.IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one description of two parts was expected', 1;
UPDATE catalog.Description SET IsCurrent = 0, IsDeleted = 1
WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND Ordinal = 2 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50004, N'Part 2 of exactly one description was expected', 1;
COMMIT TRANSACTION;
PRINT 'one part again';
GO
