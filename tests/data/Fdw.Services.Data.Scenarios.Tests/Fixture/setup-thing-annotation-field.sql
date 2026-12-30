-- FDW-8147 scenario fixture: makes ONE field entry of a data set annotation that was made through POST /catalog/datasets/{DataSetName}/annotations (no route writes a field).
-- Run:  sqlcmd -S <server> -d devConfigurationDb -b -I -v DataSetName=<the annotated data set> FieldName=<a field name> TenantId=<the annotation's tenant> -i setup-thing-annotation-field.sql
--   Then describe the field: setup-every-row-description.sql with DescriptionType=DataSetAnnotationField ThingId=<the field id this script prints> ThingName=<FieldName> TenantId=<TenantId>
--   OwnerId=<the annotation id this script prints, quoted> OwnerName=<DataSetName, quoted> VisibilityGroupId NULL. The annotation itself: DescriptionType=DataSetAnnotation ThingId=<annotation id> ThingName=<DataSetName>.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb; sqlcmd -b stops at the THROW. The row is INSERTED here, not made through a
-- route (no route makes it), so the scenario that reads it proves the read of a stored row, not a write. dev is rebuilt rather than cleaned: there is no teardown script.
-- Required, with no default. Restart the host afterwards: reads are cached. NOT RUN by its author (FDW-8147).
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-thing-annotation-field.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
DECLARE @id UNIQUEIDENTIFIER = NEWID();
INSERT INTO catalog.DataSetAnnotationFieldDescription (DataSetAnnotationConfigurationRowId, Id, [Name], FieldName, TenantId, IsCurrent, IsDeleted, CreateDate, CreateBy)
SELECT c.RowId, @id, N'$(FieldName)', N'$(FieldName)', '$(TenantId)', 1, 0, SYSDATETIMEOFFSET(), 'scenario'
FROM catalog.DataSetAnnotationConfiguration c
JOIN catalog.DataSetAnnotation a ON a.RowId = c.DataSetAnnotationRowId
WHERE a.[Name] = N'$(DataSetName)' AND a.IsCurrent = 1 AND a.IsDeleted = 0 AND c.IsCurrent = 1 AND c.IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Exactly one field entry was expected to be written: the annotation must exist with one current configuration row', 1;
SELECT a.Id AS AnnotationId, @id AS FieldId FROM catalog.DataSetAnnotation a WHERE a.[Name] = N'$(DataSetName)' AND a.IsCurrent = 1 AND a.IsDeleted = 0;
GO
