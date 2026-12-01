-- FDW-8144 scenario fixture: breaks the description of ONE thing, so a list that shows it must fail rather than show it short, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v Type=<DataContainer, DataStore or DataSet> Thing=<name> -i setup-description-broken.sql
--   The thing must EXIST with a current description of at least two parts:
--     DataContainer: the fixture container SearchParts (setup-search-containers.sql), for the @broken-container scenarios.
--     DataStore: a data store created through the API with a description longer than the host's part length; set FDW_SCENARIO_BROKEN_DATASTORE to its name.
--     DataSet: a data view created through the API with such a description; set FDW_SCENARIO_BROKEN_VIEW to its name, and FIRST create a view of it
--     and set FDW_SCENARIO_BROKEN_VIEW_CHILD to that view's name (a view cannot be made from a broken one).
-- This script takes part 1 out of use; teardown-description-broken.sql puts it back.
-- Both are required and have no default. Restart the host after this script and after its teardown: description reads are cached. NOT RUN by its author.
-- Dev only: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-description-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF N'$(Type)' NOT IN (N'DataContainer', N'DataStore', N'DataSet') THROW 50004, N'Type is DataContainer, DataStore or DataSet', 1;
IF NOT EXISTS (SELECT 1 FROM catalog.Description WHERE DescriptionType = N'$(Type)' AND ThingName = N'$(Thing)' AND Ordinal = 2 AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50002, N'The thing has no current description of two parts, so there is nothing to break', 1;
UPDATE catalog.Description SET IsCurrent = 0
WHERE DescriptionType = N'$(Type)' AND ThingName = N'$(Thing)' AND Ordinal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 1 of exactly one current description was expected', 1;
PRINT 'part 1 taken out of use';
GO
