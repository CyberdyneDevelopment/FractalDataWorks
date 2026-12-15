-- FDW-8145 scenario fixture: breaks the description of ONE thing of a domain list, so a list that shows it must fail the page, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<type> Thing=<name of the thing> -i setup-list-broken.sql
--   <type> is Pipeline, SqlScript, WebhookTrigger, Calculation, Notification, NotificationRule, Role, Permission, Identity, Connection, Evaluation, Transformation,
--   Workspace, or (FDW-8147) Schedule, Tag, NotificationList, ServerSetting, Theme, SecretManager, AuthenticationFlow, OrganizationRole, QualityRule or DataSetAnnotation. The thing must EXIST with a
--   description of one part: create it through the API (a permission: take a seeded one that is described), then set FDW_SCENARIO_BROKEN_<LIST> to its name.
--   The script numbers that part 2, so the description has no part 1; teardown-list-broken.sql numbers it 1 again.
-- Required, with no default. Restart the host after this script and after its teardown: description reads are cached. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-list-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF (SELECT COUNT(*) FROM catalog.Description WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND IsCurrent = 1 AND IsDeleted = 0) <> 1
    THROW 50002, N'The thing must have exactly one current description part: describe it in one language, in one part', 1;
UPDATE catalog.Description SET Ordinal = 2
WHERE DescriptionType = '$(DescriptionType)' AND ThingName = N'$(Thing)' AND Ordinal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 1 of exactly one current description was expected', 1;
PRINT 'the only part is now numbered 2';
GO
