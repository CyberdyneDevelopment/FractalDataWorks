-- FDW-8147 scenario fixture: gives ONE existing organization role a description text of its own (dev's roles share two texts, so no word is unique to one).
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -v RoleStoredName=<organizationId:roleName> Text="<text with a word found nowhere else>" -i setup-thing-role-text.sql
--   RoleStoredName is the role's stored name, the organization's id, a colon and the role's name; SELECT ThingName FROM catalog.Description WHERE DescriptionType = 'OrganizationRole' lists them.
--   The text of the role's one current description row is changed in place; the row keeps its parts. FDW_SCENARIO_EVERY_ROW_ORGANIZATION_ROLES_NAME is the stored name, _KEY the role's name.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb; sqlcmd -b stops at the THROW. The row is INSERTED here, not made through a
-- route (no route makes it), so the scenario that reads it proves the read of a stored row, not a write. dev is rebuilt rather than cleaned: there is no teardown script.
-- Required, with no default. Restart the host afterwards: reads are cached. NOT RUN by its author (FDW-8147).
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-thing-role-text.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF (SELECT COUNT(*) FROM catalog.Description WHERE DescriptionType = 'OrganizationRole' AND ThingName = N'$(RoleStoredName)' AND IsCurrent = 1 AND IsDeleted = 0) <> 1
    THROW 50002, N'The role must have exactly one current description part', 1;
UPDATE catalog.Description SET [Text] = N'$(Text)', ModifyDate = SYSDATETIMEOFFSET(), ModifyBy = 'scenario'
WHERE DescriptionType = 'OrganizationRole' AND ThingName = N'$(RoleStoredName)' AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one description row was expected to change', 1;
PRINT 'the role text is changed';
GO
