-- FDW-8147 scenario fixture: makes ONE notification recipient list (no route makes one) in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -v ListName=<name> TenantId=<the lists person's tenant> -i setup-thing-notification-list.sql
--   Then describe it: setup-every-row-description.sql with DescriptionType=NotificationList ThingId=<the id this script prints> ThingName=<ListName> TenantId=<TenantId> and OwnerId, OwnerName, VisibilityGroupId NULL.
--   The list shows no member (none is inserted): its member count is 0.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb; sqlcmd -b stops at the THROW. The row is INSERTED here, not made through a
-- route (no route makes it), so the scenario that reads it proves the read of a stored row, not a write. dev is rebuilt rather than cleaned: there is no teardown script.
-- Required, with no default. Restart the host afterwards: reads are cached. NOT RUN by its author (FDW-8147).
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-thing-notification-list.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF EXISTS (SELECT 1 FROM notify.NotificationList WHERE [Name] = N'$(ListName)' AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50002, N'A current notification list of that name exists already', 1;
DECLARE @id UNIQUEIDENTIFIER = NEWID();
INSERT INTO notify.NotificationList (Id, [Name], IsEnabled, TenantId, IsCurrent, IsDeleted, CreateDate, CreateBy, CreateOnBehalfOf, ModifyDate, ModifyBy, ModifyOnBehalfOf)
VALUES (@id, N'$(ListName)', 1, '$(TenantId)', 1, 0, SYSDATETIMEOFFSET(), 'scenario', 'scenario', SYSDATETIMEOFFSET(), 'scenario', 'scenario');
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one notification list was expected to be written', 1;
SELECT @id AS NotificationListId;
GO
