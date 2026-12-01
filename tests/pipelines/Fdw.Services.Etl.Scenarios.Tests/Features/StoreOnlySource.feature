@FDW-8247
Feature: A data set whose source states only its data store is read by a run
  A source of a data set is read from the data store it states, on the connection that serves that store. A source need not state a connection
  of its own, and the start of a run judges the store's own connection. So a data set whose one source states its data store and no connection
  is read by a pipeline on the ETL host, when the run's roles reach the data set, the store and the store's connection.

  The fixture is the file join's: one file data store over a file connection, whose container JoinOrders holds the orders 1, 2 and 3.

  Background:
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions
    And a data set over JoinOrders whose one source states its data store and no connection

  Scenario: A pipeline reads a data set whose source states only its data store
    When a pipeline reads the data set
    Then the run ends "Completed"
    And the data set is a "Simple" data set
    And the source "read" passed on 3 rows
