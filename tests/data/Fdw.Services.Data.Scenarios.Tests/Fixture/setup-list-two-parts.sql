-- FDW-8145 scenario fixture: stores the description of ONE thing in two parts, for the lists whose routes refuse a description long enough to be split
-- (roles, notification rules, permissions, and the data sets of FDW-8143), in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<Role|NotificationRule|Permission|DataSet> Thing=<name of the thing> First="<first part>" -i setup-list-two-parts.sql
--   The thing must EXIST with a description of one part that begins with First and goes on past it. First becomes part 1 and the rest part 2. Then set, for the
--   list (ROLES, NOTIFICATION_RULES, PERMISSIONS or DATASETS): FDW_SCENARIO_TWO_PARTS_<LIST> to the thing's name, FDW_SCENARIO_TWO_PARTS_FIRST_<LIST> to First and
--   FDW_SCENARIO_TWO_PARTS_SECOND_<LIST> to the rest. Use a text whose first ten and last ten characters appear nowhere else in it.
-- Required, with no default. Restart the host after this script and after its teardown: description reads are cached. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-list-two-parts.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF (SELECT COUNT(*) FROM catalog.Description
    WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0
      AND Ordinal = 1 AND LEFT([Text], DATALENGTH(CAST(N'$(First)' AS VARCHAR(MAX)))) = N'$(First)' AND DATALENGTH([Text]) > DATALENGTH(CAST(N'$(First)' AS VARCHAR(MAX)))) <> 1
    THROW 50002, N'The thing must have exactly one current description part that begins with First and goes on past it', 1;
BEGIN TRANSACTION;
INSERT INTO catalog.Description
    (Id, [Name], Domain, Implementation, DescriptionType, DescriptionSubType, ThingId, Language, Ordinal, ThingName, OwnerName, OwnerId, [Text], TenantId, VisibilityGroupId)
SELECT NEWID(), LEFT([Name], LEN([Name]) - 1) + '2', Domain, Implementation, DescriptionType, DescriptionSubType, ThingId, Language, 2, ThingName, OwnerName, OwnerId,
       SUBSTRING([Text], DATALENGTH(CAST(N'$(First)' AS VARCHAR(MAX))) + 1, DATALENGTH([Text])), TenantId, VisibilityGroupId
FROM catalog.Description
WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND Ordinal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 2 of exactly one description was expected', 1;
UPDATE catalog.Description SET [Text] = N'$(First)'
WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND Ordinal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50004, N'Part 1 of exactly one description was expected', 1;
COMMIT TRANSACTION;
PRINT 'stored in two parts';
GO
