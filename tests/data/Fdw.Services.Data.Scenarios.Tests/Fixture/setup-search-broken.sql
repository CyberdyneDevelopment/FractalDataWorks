-- FDW-8143 scenario fixture: breaks the description of ONE data set, so the data set list must fail rather than show it short, in ConfigurationDb.
-- Run:  sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataSet=<data set name> -i setup-search-broken.sql
--   The data set must EXIST with a description of at least two parts. The data set routes refuse a description of more than 500 characters, so create it
--   through the API with a shorter one and split it with setup-list-two-parts.sql (DescriptionType=DataSet), then set FDW_SCENARIO_BROKEN_DATASET to its name. This script takes part 1 out of use; teardown-search-broken.sql puts it back.
-- Required, with no default. Restart the host after this script and after its teardown: description reads are cached. NOT RUN by its author.
-- Dev only, as the other scripts of this folder: refuses to run on any database but devConfigurationDb. sqlcmd -b stops at the THROW.
SET NOCOUNT ON;
IF DB_NAME() <> N'devConfigurationDb' THROW 50001, N'setup-search-broken.sql runs only on devConfigurationDb', 1;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF NOT EXISTS (SELECT 1 FROM catalog.Description WHERE DescriptionType = 'DataSet' AND ThingName = N'$(DataSet)' AND Ordinal = 2 AND IsCurrent = 1 AND IsDeleted = 0)
    THROW 50002, N'The data set has no current description of two parts, so there is nothing to break', 1;
UPDATE catalog.Description SET IsCurrent = 0
WHERE DescriptionType = 'DataSet' AND ThingName = N'$(DataSet)' AND Ordinal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
IF @@ROWCOUNT <> 1 THROW 50003, N'Part 1 of exactly one current description was expected', 1;
PRINT 'part 1 taken out of use';
GO
