@FDW-7503 @P1 @DataIntegrity
Feature: Data store discovery options
  The options for discovering the schema of a data store say which schemas to leave out and, when a list is given, which are the only ones to read.
  Converted from DataStoreDiscoveryOptionsTests.IncludeOnlySchemasDefaultsToNull (1 of 7 tests; the six that read back a value that was set were dropped).

  Scenario: Discovery options stated without an include list hold none
    When discovery options are stated that exclude the schemas "sys, INFORMATION_SCHEMA, guest", discover views, indexes, foreign keys and descriptions, and give no include list
    Then the options hold no include list
