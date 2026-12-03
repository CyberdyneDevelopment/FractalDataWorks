@FDW-8481
Feature: A pipeline reads a Federated data set that states no strategy
  A data set whose sources are in two data stores is Federated. One that states no strategy reads under the host's federation setting, or under the
  Federated kind's declared default when the host states none (FDW-6806); before FDW-8481 neither gateway was given the setting and the read was
  refused. Over the file join's fixture: a union of the orders' regions in one data store with the region codes of a second store over the same
  connection. Three orders and two regions are five rows.

  Scenario: A pipeline reads a Federated data set that states no strategy
    Given a file data store over the file join fixture, with the containers JoinOrders and JoinRegions
    And a second file data store over the file join fixture
    And a data set that unions the orders' regions of the first store with the region codes of the second, stating no strategy
    When a pipeline reads the data set
    Then the run ends "Completed"
    And the data set is a "Federated" data set
    And the data set states no federation strategy
    And the source "read" passed on 5 rows
