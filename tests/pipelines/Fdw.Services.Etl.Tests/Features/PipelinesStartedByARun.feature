@FDW-8530 @P0 @Security
Feature: What a pipeline another run starts may reach
  A pipeline started by an Execute pipeline step or by an orchestration node is judged for what it reads and writes before it runs, by the judgment every start is
  given: the run's roles must carry the permission on each data set, data store and connection the pipeline uses. A pipeline that reaches what the roles do not carry is
  not started.

  Background:
    Given the data store "Feeds" is served by the connection "FeedsDb"
    And the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the connection "FeedsDb" is visible to the caller

  Scenario: A pipeline a step starts is started when the roles carry what it reads
    Given the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a pipeline that a step of the run starts reads the data set "Orders"
    Then the run may start
    And the pipeline is started

  Scenario: A pipeline a step starts that reads what the roles do not carry is refused and not started
    Given the run acts with roles that carry "datastores:read" and "connections:read"
    When a pipeline that a step of the run starts reads the data set "Orders"
    Then the run may not start, the reason saying "the roles do not carry datasets:read, which reading data set 'Orders' needs"
    And the pipeline is not started

  Scenario: A pipeline an orchestration node starts is started when the roles carry what it reads
    Given the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a pipeline that an orchestration node of the run starts reads the data set "Orders"
    Then the run may start
    And the pipeline is started

  Scenario: A pipeline an orchestration node starts that reads what the roles do not carry is refused and not started
    Given the run acts with roles that carry "datasets:read" and "datastores:read"
    When a pipeline that an orchestration node of the run starts reads the data set "Orders"
    Then the run may not start, the reason saying "the roles do not carry connections:read, which reading connection 'FeedsDb' of data store 'Feeds' needs"
    And the pipeline is not started
