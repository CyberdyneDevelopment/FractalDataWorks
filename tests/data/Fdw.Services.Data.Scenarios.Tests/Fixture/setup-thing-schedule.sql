-- FDW-8147 scenario fixture: makes ONE schedule, switched off and firing in 2099, in ConfigurationDb (the create route needs a pipeline, run roles and the scheduler host).
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -v ScheduleName=<name> PipelineId=<an id> PipelineName=<name> TenantId=<the lists person's tenant> -i setup-thing-schedule.sql
--   IsEnabled is 0, so the scheduler reconciles it and never fires it. PipelineId is stored as given: the list reads the stored name and does not resolve the pipeline.
--   Then describe it: setup-every-row-description.sql with DescriptionType=Schedule ThingId=<the id this script prints> ThingName=<ScheduleName> TenantId=<TenantId> and OwnerId, OwnerName, VisibilityGroupId NULL.
--   NOT CHECKED: whether a schedule with no run role row reads back through the provider (the create route requires one run role; the read does not).
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb; sqlcmd -b stops at the THROW. The row is INSERTED here, not made through a
-- route (no route makes it), so the scenario that reads it proves the read of a stored row, not a write. dev is rebuilt rather than cleaned: there is no teardown script.
-- Required, with no default. Restart the host afterwards: reads are cached. NOT RUN by its author (FDW-8147).
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-thing-schedule.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF EXISTS (SELECT 1 FROM sched.Schedule WHERE [Name] = N'$(ScheduleName)' AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50002, N'A current schedule of that name exists already', 1;
DECLARE @id UNIQUEIDENTIFIER = NEWID();
INSERT INTO sched.Schedule (Id, [Name], Domain, Implementation, TenantId, IsCurrent, IsDeleted, CreateDate, CreateBy)
VALUES (@id, N'$(ScheduleName)', 'Schedule', 'Cron', '$(TenantId)', 1, 0, SYSDATETIMEOFFSET(), 'scenario');
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one schedule row was expected to be written', 1;
INSERT INTO sched.ScheduleConfiguration
    (Id, ScheduleRowId, PipelineName, PipelineId, IsEnabled, MaxRetries, RetryDelaySeconds, ConsecutiveFailures, TimeZoneId, MissedFireRule, CronExpression, TenantId, IsCurrent, IsDeleted, CreateDate, CreateBy)
SELECT NEWID(), s.RowId, N'$(PipelineName)', '$(PipelineId)', 0, 0, 0, 0, N'UTC', 'Skip', '0 0 0 1 1 ? 2099', '$(TenantId)', 1, 0, SYSDATETIMEOFFSET(), 'scenario'
FROM sched.Schedule s WHERE s.Id = @id AND s.IsCurrent = 1 AND s.IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50004, N'Exactly one schedule configuration row was expected to be written', 1;
SELECT @id AS ScheduleId;
GO
