-- FDW-8147 scenario fixture: gives ONE existing thing of a list that reads every row a description of one part, in ConfigurationDb, for a thing that no
-- route describes (a notification recipient list, the text of a quality rule's reference value, an annotation or an annotation's field) or one the run prefers to describe here.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DescriptionType=<type> ThingId=<id> ThingName=<name> Text="<text>" Language=<language> ^
--         TenantId=<the thing's tenant> VisibilityGroupId=<'<id>' or NULL> OwnerId=<'<id>' or NULL> OwnerName=<'<name>' or NULL> -i setup-every-row-description.sql
--   <type> is Schedule, Tag, NotificationList, ServerSetting, Theme, SecretManager, AuthenticationFlow, OrganizationRole, Evaluation (a quality rule is one: the
--   route writes its description), QualityInReferenceSetValue,
--   DataSetAnnotation or DataSetAnnotationField. ThingId, ThingName, TenantId and VisibilityGroupId are those of the thing's own row (for a reference value or a
--   field, the row of the value or the field); Language is the server's DescriptionLanguage. A contained thing (QualityInReferenceSetValue, DataSetAnnotationField)
--   states its owner, the rule or the annotation, in OwnerId and OwnerName; any other states NULL for both. VisibilityGroupId, OwnerId and OwnerName are written into
--   the script as they are given, so a value is quoted and NULL is not.
--   The thing must have no current description in that language: teardown-every-row-description.sql removes the row this script wrote.
-- Required, with no default. Restart the host after this script and after its teardown: description reads are cached. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-every-row-description.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF EXISTS (SELECT 1 FROM catalog.Description
           WHERE DescriptionType = '$(DescriptionType)' AND ThingId = '$(ThingId)' AND Language = '$(Language)' AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50002, N'The thing already has a current description in that language: change it through its route, or remove it first', 1;
-- The domain and implementation names every description row carries, read from the rows the service wrote; a database with none is not ready for this script.
IF NOT EXISTS (SELECT 1 FROM catalog.Description WHERE IsCurrent = 1 AND IsDeleted = 0)
    THROW 50003, N'No description row to read the domain and implementation names from: describe one thing through the API first', 1;
INSERT INTO catalog.Description
    (Id, [Name], Domain, Implementation, DescriptionType, DescriptionSubType, ThingId, Language, Ordinal, ThingName, OwnerName, OwnerId, [Text], TenantId, VisibilityGroupId)
SELECT TOP 1 NEWID(), CONCAT('$(DescriptionType)', '/Text/', LOWER('$(ThingId)'), '/', '$(Language)', '/1'), Domain, Implementation, '$(DescriptionType)', 'Text',
       '$(ThingId)', '$(Language)', 1, N'$(ThingName)', $(OwnerName), $(OwnerId), N'$(Text)', '$(TenantId)', $(VisibilityGroupId)
FROM catalog.Description
WHERE IsCurrent = 1 AND IsDeleted = 0
ORDER BY RowId;
IF @@ROWCOUNT <> 1 THROW 50004, N'Exactly one description row was expected to be written', 1;
PRINT 'described';
GO
