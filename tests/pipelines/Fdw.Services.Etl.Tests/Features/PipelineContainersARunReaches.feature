@FDW-8269 @P0 @Security
Feature: The start of a run judges the connection behind a container the pipeline reads or writes
  Wherever the start of a run reaches a data store, it reaches the connection that serves it: a source of a data set, what a Graph data set
  reads, and a container the pipeline's own components and stages name. Nothing re-checks a permission while the run goes, so a container
  is judged with its store's connection at the start, with connections:read for a read and connections:write for a write.

  Background:
    Given the data store "Feeds" is served by the connection "FeedsDb"
    And the container "dbo"."Orders" of "Feeds" is visible to the caller

  Scenario: A container the pipeline reads may start when the roles reach its store's connection
    Given the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datastores:read" and "connections:read"
    When a run whose pipeline reads the container "dbo"."Orders" of "Feeds" is started
    Then the run may start

  Scenario: A container whose store's connection the caller cannot see may not start
    Given the connection "FeedsDb" is not visible to the caller
    And the run acts with roles that carry "datastores:read" and "connections:read"
    When a run whose pipeline reads the container "dbo"."Orders" of "Feeds" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A container read without the connection permission may not start
    Given the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datastores:read" and "datasets:read"
    When a run whose pipeline reads the container "dbo"."Orders" of "Feeds" is started
    Then the run may not start, the reason saying "the roles do not carry connections:read, which reading connection 'FeedsDb' of data store 'Feeds' needs"

  Scenario: A container write without the connection write permission may not start
    Given the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datastores:write", "datastores:read" and "connections:read"
    When a run whose pipeline writes the container "dbo"."Orders" of "Feeds" is started
    Then the run may not start, the reason saying "the roles do not carry connections:write, which writing connection 'FeedsDb' of data store 'Feeds' needs"
