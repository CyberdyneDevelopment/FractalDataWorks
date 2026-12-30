@FDW-7988 @P0 @Security
Feature: Starting a pipeline that uses a table it creates itself
  A pipeline may read and write a table that is not a recorded container of its data store: one it creates in an early step and drops in a late one.
  The start of its run judges the data store, the path and the run roles' permission, and asks the store's connection nothing; the run looks the table
  up when a step first needs it. A table that is recorded where the caller cannot see it is still refused, and so is every table that is not recorded
  while the setting UnrecordedContainersInRuns is Refused.

  Background:
    Given the run's roles carry "datastores:read", "datastores:write" and "connections:write"
    And the data store "Feeds" is visible to the caller

  Scenario: A table the pipeline creates itself does not stop its start
    Given the table "tmp"."orders" of "Feeds" is not recorded
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is accepted
    And the start asked no running pipeline's held tables for it

  Scenario: A table recorded where the caller cannot see it stops the start
    Given the table "tmp"."orders" of "Feeds" is recorded where the caller cannot see it
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is refused saying "container 'orders' in path 'tmp' of data store 'Feeds' is not visible to the caller"

  Scenario: The setting keeps runs to recorded tables
    Given the setting refuses tables that are not recorded
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is refused saying "UnrecordedContainersInRuns"

  Scenario: A path the caller cannot reach stops the start
    Given the path "tmp" of "Feeds" is not visible to the caller
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is refused saying "path 'tmp' of data store 'Feeds' is not visible to the caller"

  Scenario: A judgment that broke is the start's answer and not a refusal
    Given the judgment of the table "tmp"."orders" of "Feeds" breaks
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start fails with "the judgment broke" and is not a refusal

  Scenario: Roles without the write permission are refused at the start
    Given the run's roles carry "datastores:read"
    And the table "tmp"."orders" of "Feeds" is not recorded
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is refused saying "datastores:write"

  Scenario: A store the caller cannot reach is refused before any table is judged
    Given the data store "Feeds" is not visible to the caller
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is refused saying "data store 'Feeds' is not visible to the caller"
    And no table was judged

  Scenario: A recorded table the caller sees is not judged
    Given the table "tmp"."orders" of "Feeds" is recorded and visible
    When a run that writes the table "tmp"."orders" of "Feeds" is started
    Then the start is accepted
    And no table was judged
