@FDW-8053
Feature: A pipeline's merge join answers a key pair that differs only in case by the server's setting
  Each server states whether its in-memory joins ignore case when they match text: the server setting InMemoryJoinIgnoresCase. A graph pipeline's
  merge join runs in memory on the ETL host when its inputs come from a store that does not join in the store, such as a file store.

  The fixture is the file join's: JoinOrders holds the orders 1 "East", 2 "west" and 3 "North"; JoinRegions holds the regions "East" and "WEST". A
  pipeline reads each file with a container source and merge-joins them, inner, on the order's region and the region's code. "west" and "WEST" differ
  only in case. The run states how many rows the join passed on: 2 when the server ignores case, 1 when it does not. 3 would be a join that was not
  run.

  Background:
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions

  @merge-true
  Scenario: A server that ignores case joins "west" to "WEST" in a merge join
    Given the server states "true" for InMemoryJoinIgnoresCase
    When a pipeline merge-joins each order to the region whose code is the order's region
    Then the run ends "Completed"
    And the component "join" passed on 2 rows

  @merge-false
  Scenario: A server that matches case does not join "west" to "WEST" in a merge join
    Given the server states "false" for InMemoryJoinIgnoresCase
    When a pipeline merge-joins each order to the region whose code is the order's region
    Then the run ends "Completed"
    And the component "join" passed on 1 rows
