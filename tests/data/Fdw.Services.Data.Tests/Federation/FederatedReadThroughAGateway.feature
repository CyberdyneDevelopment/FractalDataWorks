@FDW-8481
Feature: A gateway a factory builds reads a Federated data set under the host's federation settings
  A Federated data set that states no strategy reads under the host's DataStores:Federation:DefaultStrategy, or under the Federated kind's declared
  default when the host states none (FDW-6806). Each gateway factory is given the settings the host registered and passes them to the gateway it builds.

  Background:
    Given a Federated data set over two data stores, stating no strategy, whose sources hold 2 and 1 rows in a union

  Scenario: The standard gateway of a host that states no setting reads under the declared default
    Given the host states no federation setting
    When the data set is read through a gateway the standard factory builds
    Then the read answers 3 rows
    And the read ran under the strategy "Optimized"

  Scenario: The standard gateway reads under the strategy the host states
    Given the host states "Sequential" as its default federation strategy
    When the data set is read through a gateway the standard factory builds
    Then the read answers 3 rows
    And the read ran under the strategy "Sequential"

  Scenario: The ETL gateway of a host that states no setting reads under the declared default
    Given the host states no federation setting
    When the data set is read through a gateway the ETL factory builds
    Then the read answers 3 rows
    And the read ran under the strategy "Optimized"

  Scenario: The ETL gateway reads under the strategy the host states
    Given the host states "Sequential" as its default federation strategy
    When the data set is read through a gateway the ETL factory builds
    Then the read answers 3 rows
    And the read ran under the strategy "Sequential"
