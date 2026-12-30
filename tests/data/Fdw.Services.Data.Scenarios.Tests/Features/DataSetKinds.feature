@FDW-8007
Feature: A data set's kind follows its sources
  A person who changes the sources of a data set never states its kind. The kind follows the sources, up as they are added and back as they are
  removed, everything that stays is kept, and nothing is dropped in silence.

  A failure forced in the middle of a move cannot be driven on a running host, and no switch for it is built into one. RecursiveCascadeSaveTests
  (FDW-7136) holds that a failed move leaves the original whole.

  A Federated data set combines its sources in memory and does not page in the store (FDW-876, FDW-884), so the row route refuses a page of it
  (DATA-20004). Its scenario records that refusal; it reads no rows from it.

  Background:
    Given a person who may read and change data sets
    And a data set of one source over the orders container

  @FDW-6806
  Scenario: A second source joined in the same data store makes the data set Compound
    When the person adds the customers source, joined to the orders source
    Then the answer status is 200
    And the data set is a "Compound" data set
    And the data set keeps its identity, its first field and its first source
    And reading the data set answers 2 rows

  @FDW-6806
  Scenario: A second source in a union in the same data store makes the data set Compound
    When the person adds the customers source in a union
    Then the answer status is 200
    And the data set is a "Compound" data set
    And the data set keeps its identity, its first field and its first source
    And reading the data set answers 5 rows

  @FDW-6806
  Scenario: A source in another data store makes the data set Federated with no strategy stated
    Given a second data store over the same connection holds the regions container
    When the person adds the regions source in a union
    Then the answer status is 200
    And the data set is a "Federated" data set
    And the data set states no federation strategy
    And the data set keeps its identity, its first field and its first source
    When the person reads the data set a page at a time
    Then the answer status is 400
    And the answer carries the code DATA-20004
    And the answer lists "kind 'Federated' does not page in the store"

  @FDW-6807
  Scenario: Going back to one source is refused while anything would be left behind
    Given the data set has gained the customers source, joined to the orders source
    When the person leaves only the orders source and removes nothing else
    Then the answer status is 400
    And the answer carries the code DATASETS-20042
    And the answer lists "the join of Orders and Customers (Inner)"
    And the answer lists "joins: []"
    And the answer lists "sourceCombination 'Join'"
    And the answer lists "field 'CustomerKey'"
    And the data set is a "Compound" data set

  @FDW-6807
  Scenario: Removing everything in one request makes the data set Simple again
    Given the data set has gained the customers source, joined to the orders source
    When the person leaves only the orders source and removes the joined field, the joins and the combination
    Then the answer status is 200
    And the data set is a "Simple" data set
    And the data set keeps its identity, its first field and its first source
    And reading the data set answers 3 rows

  @FDW-6807
  Scenario: A stated federation strategy is never dropped
    Given a second data store over the same connection holds the regions container
    And the data set has gained the regions source in a union with the "Parallel" strategy
    When the person leaves only the orders source and removes the combination
    Then the answer status is 400
    And the answer carries the code DATASETS-20042
    And the answer lists "federationStrategy 'Parallel'"
    And the data set is a "Federated" data set
    When the person leaves only the orders source and removes the combination and the strategy
    Then the answer status is 200
    And the data set is a "Simple" data set
    And the data set keeps its identity, its first field and its first source
    And reading the data set answers 3 rows

  @FDW-6806
  Scenario: A strategy that does not exist is refused at save
    Given a second data store over the same connection holds the regions container
    When the person adds the regions source in a union with the "NoSuchStrategy" strategy
    Then the answer status is 400
    And the answer carries the code DATASETS-20003
    And the data set is a "Simple" data set
