-- FDW-8147 scenario fixture: makes ONE reference value of a quality rule that was made through POST /quality/rules (no route writes a reference value).
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -v RuleId=<the id the create answered> ValueName=<name> Value=<value> TenantId=<the rule's tenant> -i setup-thing-reference-value.sql
--   Then describe the value: setup-every-row-description.sql with DescriptionType=QualityRuleReferenceValue ThingId=<the value id this script prints> ThingName=<ValueName> TenantId=<TenantId>
--   OwnerId=<RuleId, quoted> OwnerName=<the rule's stored name, quoted: dataSetName:ruleType> VisibilityGroupId NULL (a contained thing states its owner).
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb; sqlcmd -b stops at the THROW. The row is INSERTED here, not made through a
-- route (no route makes it), so the scenario that reads it proves the read of a stored row, not a write. dev is rebuilt rather than cleaned: there is no teardown script.
-- Required, with no default. Restart the host afterwards: reads are cached. NOT RUN by its author (FDW-8147).
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-thing-reference-value.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DECLARE @id UNIQUEIDENTIFIER = NEWID();
INSERT INTO quality.QualityRuleReferenceValue (QualityRuleConfigurationRowId, Id, [Name], [Value], TenantId, IsCurrent, IsDeleted, CreateDate, CreateBy)
SELECT c.RowId, @id, N'$(ValueName)', N'$(Value)', '$(TenantId)', 1, 0, SYSDATETIMEOFFSET(), 'scenario'
FROM quality.QualityRuleConfiguration c
JOIN quality.QualityRule r ON r.RowId = c.QualityRuleRowId
WHERE r.Id = '$(RuleId)' AND r.IsCurrent = 1 AND r.IsDeleted = 0 AND c.IsCurrent = 1 AND c.IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one reference value was expected to be written: the rule must exist with one current configuration row', 1;
SELECT @id AS ReferenceValueId;
GO
