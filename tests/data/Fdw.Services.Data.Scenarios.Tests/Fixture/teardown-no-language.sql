-- FDW-10803 scenario fixture teardown: switches the server setting DescriptionLanguage on again, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -i teardown-no-language.sql
-- No route switches it off: DescriptionLanguage is required, and a write that switches it off is refused (SETTINGS-22963). A route does put it back on, so this teardown works
-- from either state: it switches the current DescriptionLanguage record on whether it is on or off (the language-put-back window leaves it on, the no-language window off), and
-- fails only when there is not exactly one current record. Restart the hosts after this script. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'teardown-no-language.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
UPDATE c SET IsActive = 1
FROM settings.ServerSettingConfiguration c
JOIN settings.ServerSetting s ON s.RowId = c.ServerSettingRowId AND s.IsCurrent = 1 AND s.IsDeleted = 0
WHERE s.[Name] = N'DescriptionLanguage' AND c.IsCurrent = 1 AND c.IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50002, N'Exactly one current DescriptionLanguage was expected', 1;
PRINT 'the description language is switched on again';
GO
