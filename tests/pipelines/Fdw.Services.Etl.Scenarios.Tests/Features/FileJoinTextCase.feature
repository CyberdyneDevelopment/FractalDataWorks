@FDW-8053
Feature: A file join answers a key pair that differs only in case by the server's setting
  Each server states whether its in-memory joins ignore case when they match text: the server setting InMemoryJoinIgnoresCase. A file connection
  joins in memory, and it asks the setting only when two key texts of a join differ in case alone.

  The fixture holds two files of one file data store. JoinOrders holds the orders 1 "East", 2 "west" and 3 "North"; JoinRegions holds the regions
  "East" and "WEST". The data set joins an order to the region whose code is the order's region, inner, so an order with no region is not read.
  "west" and "WEST" differ only in case. A pipeline on the ETL host reads the data set and the run states how many rows its source passed on:
  2 when the server ignores case, 1 when it does not. 3 would be a join that was not run.

  Background:
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions
    And a data set that joins each order to the region whose code is the order's region

  @setting-true
  Scenario: A server that ignores case joins "west" to "WEST"
    Given the server states "true" for InMemoryJoinIgnoresCase
    When a pipeline reads the data set
    Then the run ends "Completed"
    And the data set is a "Compound" data set
    And the source "read" passed on 2 rows

  @setting-false
  Scenario: A server that matches case does not join "west" to "WEST"
    Given the server states "false" for InMemoryJoinIgnoresCase
    When a pipeline reads the data set
    Then the run ends "Completed"
    And the data set is a "Compound" data set
    And the source "read" passed on 1 rows
