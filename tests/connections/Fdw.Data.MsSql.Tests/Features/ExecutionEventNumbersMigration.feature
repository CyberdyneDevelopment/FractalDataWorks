@FDW-9639 @RealSqlServer
Feature: The FDW-9639 migration makes an execution item's event numbers unique
  scripts/migrations/FDW-9639.sql of the databases repository runs on every OpsDb before the publish that makes IX_ops_ExecutionEvent_ExecutionItemId
  unique (FDW-9639). Each scenario runs it, as sqlcmd runs it, on a throwaway database of its own on the SQL Server FDW_TEST_MSSQL_CONNECTION names,
  built from the databases repository FDW_TEST_DATABASES_PATH names: its ops.ExecutionItem and ops.ExecutionEvent files, with the event index of 1.9,
  which is not unique. Without FDW_TEST_MSSQL_CONNECTION each scenario is skipped and says so.

  Scenario: Repeated numbers are numbered again in the order they were written, the index is made unique, and a second run has nothing to do
    Given an OpsDb whose event index is not unique
    And the item "a" holds events numbered "1, 2, 2, 3"
    And the item "b" holds events numbered "1, 2"
    When the FDW-9639 migration runs
    Then it printed "FDW-9639: 1 execution item(s) renumbered; 2 event(s) renumbered; 1 index made unique (IX_ops_ExecutionEvent_ExecutionItemId)."
    And the item "a" holds events numbered "1, 2, 3, 4", in the order they were written
    And the item "b" holds events numbered "1, 2", in the order they were written
    And the event index is unique
    And an event that repeats number 2 of the item "b" is refused
    When the FDW-9639 migration runs
    Then it printed "FDW-9639: no execution item repeats an event number and IX_ops_ExecutionEvent_ExecutionItemId is unique: nothing to do."
    And the item "a" holds events numbered "1, 2, 3, 4", in the order they were written

  Scenario: A database that is not an OpsDb is refused, and nothing is changed
    Given a database with no ops.ExecutionEvent
    When the FDW-9639 migration runs
    Then it stopped with the error 59639
