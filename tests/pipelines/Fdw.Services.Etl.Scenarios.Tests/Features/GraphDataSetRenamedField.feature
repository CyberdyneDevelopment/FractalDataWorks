@FDW-8516
Feature: A Graph data set answers a field under its own name, whatever output field feeds it
  A Graph data set states, for each of its fields out, the output field of its graph that feeds it. A read answers the field under the field's own name with the
  value of the output field that feeds it. Before FDW-8516 a field fed under another name was missing from every row of the answer, and a pipeline that read the
  data set got null for it: a data set converted from a Simple data set that renamed a field lost it that way.

  The fixture is the file join's: one file data store over a file connection, whose container JoinOrders holds the orders 1, 2 and 3 in the columns Id and Region.
  The Graph data set has one ContainerSource component over JoinOrders and puts out OrderId, fed by the output field Id, and Region.

  Background:
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions
    And a Graph data set over JoinOrders whose field OrderId is fed by the output field Id

  Scenario: A pipeline reads the renamed field with its value
    When a pipeline reads the data set and keeps the rows whose OrderId is "2"
    Then the run ends "Completed"
    And the source "read" passed on 3 rows
    And the component "keep" passed on 1 rows
