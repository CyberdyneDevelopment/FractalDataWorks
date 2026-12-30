@FDW-8269 @P0 @Security
Feature: What the start of a run judges for a Graph data set and the data sets it nests
  Each kind of data set states what a run reads through it and what a run writes through it. A Graph data set reads what its components name:
  data sets, data stores and containers of data stores. The start of a run judges each one as it judges the same thing named anywhere else:
  a data set with its datasets permission and then what it reads in turn, a data store and the connection that serves it, a container through
  the same check as a container the pipeline names, plus the store's connection. Data sets nested past the read's own limit, or in a cycle, are
  refused at the start with the read's own codes. A data set a run cannot read or write (a Variation, a Graph that is not bound, a write to a
  Graph) is refused at the start with its own code, as the read or the load refuses it.

  Background:
    Given the data store "Feeds" is served by the connection "FeedsDb"

  Scenario: A Graph data set whose component reads a container may start when the roles reach the store, its connection and the container
    Given the Graph data set "Regions" has a component that reads the container "dbo"."Regions" of "Feeds"
    And the container "dbo"."Regions" of "Feeds" is visible to the caller
    And the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may start

  Scenario: A Graph data set's container may not start without the data store permission
    Given the Graph data set "Regions" has a component that reads the container "dbo"."Regions" of "Feeds"
    And the container "dbo"."Regions" of "Feeds" is visible to the caller
    And the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datasets:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, the reason saying "the roles do not carry datastores:read, which reading data store 'Feeds' needs"

  Scenario: A Graph data set's container may not start when the store's connection is not visible
    Given the Graph data set "Regions" has a component that reads the container "dbo"."Regions" of "Feeds"
    And the container "dbo"."Regions" of "Feeds" is visible to the caller
    And the connection "FeedsDb" is not visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A Graph data set whose component selects from a data store is judged on that store's connection
    Given the Graph data set "Regions" has a component that selects from the data store "Feeds"
    And the connection "FeedsDb" is not visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A data set a Graph reads that the caller cannot see may not start
    Given the Graph data set "Regions" has a component that reads the data set "Orders"
    And the data set "Orders" is not visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, the reason saying "data set 'Orders' is not visible to the caller"

  Scenario: A data set a Graph reads is judged on its own sources
    Given the Graph data set "Regions" has a component that reads the data set "Orders"
    And the data set "Orders" has one source, "Main", that states the data store "Feeds" and no connection
    And the connection "FeedsDb" is not visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, the reason naming the connection of the data store "Feeds"

  Scenario: A data store a Graph only intends to read is not judged
    Given the Graph data set "Regions" has a component that reads the container "dbo"."Regions" of "Feeds"
    And the Graph data set "Regions" intends to read the data store "Elsewhere"
    And the container "dbo"."Regions" of "Feeds" is visible to the caller
    And the connection "FeedsDb" is visible to the caller
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may start

  Scenario: Data sets nested past the read's limit may not start
    Given the Graph data set "Regions" has a component that reads the data set "Orders"
    And the nesting check of "Regions" answers "GraphDataSetDepthExceeded"
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, with the data code "GraphDataSetDepthExceeded"

  Scenario: Data sets that read each other in a cycle may not start
    Given the Graph data set "Regions" has a component that reads the data set "Regions"
    And the nesting check of "Regions" answers "GraphDataSetCycle"
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, with the data code "GraphDataSetCycle"

  Scenario: A lookup of a nested data set that broke is the start's answer and not a refusal
    Given the Graph data set "Regions" has a component that reads the data set "Orders"
    And the lookup of the data set "Orders" breaks
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run's start fails with "the lookup broke" and is not a refusal

  Scenario: A Variation may not start, because a run does not read one
    Given the Variation "MyOrders" views the data set "Orders"
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "MyOrders" is started
    Then the run may not start, with the code "PipelineRunDataSetNotRunnable" and the reason saying "data set 'MyOrders' is not read by a run"

  Scenario: A Graph data set that reads a Variation may not start
    Given the Graph data set "Regions" has a component that reads the data set "MyOrders"
    And the Variation "MyOrders" views the data set "Orders"
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Regions" is started
    Then the run may not start, with the code "PipelineRunDataSetNotRunnable" and the reason saying "data set 'MyOrders' is not read by a run"

  Scenario: A Graph data set that is not bound may not start
    Given the Graph data set "Draft" is not bound
    And the run acts with roles that carry "datasets:read", "datastores:read" and "connections:read"
    When a run that reads the data set "Draft" is started
    Then the run may not start, with the code "PipelineRunDataSetNotRunnable" and the reason saying "data set 'Draft' is not read by a run"

  Scenario: A run that writes a Graph data set may not start, because a load writes only a data set with one source
    Given the Graph data set "Regions" has a component that reads the container "dbo"."Regions" of "Feeds"
    And the run acts with roles that carry "datasets:write", "datastores:write" and "connections:write"
    When a run that writes the data set "Regions" is started
    Then the run may not start, with the code "PipelineRunDataSetNotRunnable" and the reason saying "data set 'Regions' is not written by a run"
