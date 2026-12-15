@FDW-8269 @FDW-8295
Feature: A Graph data set is saved, read back with its graph, and read by a run judged store by store
  A Graph data set keeps its graph as children of its record: its components, the fields it puts out and what feeds each. FDW-8295 made those
  children savable and readable (the federation options list had no save command, so every Graph save and every read with children failed).
  FDW-8269 made the start of a run judge what a Graph data set reads: the data store each component reads, the container, and the connection
  that serves the store, with the run's roles.

  The fixture is the file join's: one file data store over a file connection, whose container JoinOrders holds the orders 1, 2 and 3. The Graph
  data set has one ContainerSource component over JoinOrders and puts out its Id and Region.

  Background:
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions
    And a Graph data set over JoinOrders that the host validates as sound and saves

  Scenario: A saved Graph data set reads back with its graph and a pipeline reads it
    Then the Graph data set reads back with its one component and its two fields out
    When a pipeline reads the data set
    Then the run ends "Completed"
    And the data set is a "Graph" data set
    And the source "read" passed on 3 rows

  Scenario: A run whose roles do not carry connections:read may not start on a Graph data set
    When a pipeline that reads the data set is started with a role that does not carry connections:read
    Then the start is refused with 400 saying "connections:read"
