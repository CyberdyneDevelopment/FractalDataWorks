-- FDW-10803 scenario fixture: switches the server setting DescriptionLanguage off, so the hosts have no description language, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -i setup-no-language.sql
-- No route does it: DescriptionLanguage is required, and a write that switches it off is refused (SETTINGS-22963). Restart the hosts after this script. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-no-language.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
UPDATE c SET IsActive = 0
FROM settings.ServerSettingConfiguration c
JOIN settings.ServerSetting s ON s.RowId = c.ServerSettingRowId AND s.IsCurrent = 1 AND s.IsDeleted = 0
WHERE s.[Name] = N'DescriptionLanguage' AND c.IsCurrent = 1 AND c.IsDeleted = 0 AND c.IsActive = 1;
IF @@ROWCOUNT <> 1 THROW 50002, N'Exactly one active DescriptionLanguage was expected', 1;
PRINT 'the description language is switched off';
GO
