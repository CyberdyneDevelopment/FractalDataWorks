@FDW-9173
Feature: A data store with a tree is written through every route that removes part of it
  A data store holds paths and each path holds containers. Removing a path or a container retires the workspace links it held, so every route that
  removes part of a store's tree (a delete of the store, a connect, a save of the store with its paths changed, a discovery) must answer for each row
  it removes. hs876 saw the first run of these answer 400 SERVICES-21070 for a store with a tree, after the rows had been retired.

  The abstract stores each scenario makes are removed after it.

  Background:
    Given a person who holds datastores:write

  @FDW-8723
  Scenario: Deleting a data store that has a tree removes it
    Given an abstract data store with a Table container
    When the person deletes the data store
    Then the answer is a removal
    And the answer does not carry the code SERVICES-21070
    And the data store is no longer there

  @FDW-8723
  Scenario: Connecting a data store that has a tree answers for the rows it replaces
    Given an abstract data store with a Table container
    When the person connects the data store to the scenario connection
    Then the answer status is 200
    And the answer does not carry the code SERVICES-21070
    And the data store holds its planned path

  @FDW-8723
  Scenario: Saving a data store with a path left out answers for the path and its containers
    Given an abstract data store with a Table container
    When the person saves the data store with the path Replanned in place of its planned path
    Then the answer status is 200
    And the answer does not carry the code SERVICES-21070
    And the data store holds the path Replanned and not its planned path

  @FDW-8723
  Scenario: Saving a data store with every path kept answers for none
    Given an abstract data store with a Table container
    When the person saves the data store keeping its planned path
    Then the answer status is 200
    And the answer does not carry the code SERVICES-21070
    And the data store holds its planned path

  @FDW-8723
  Scenario: Discovering a connected data store that has a tree answers for the rows it replaces
    Given an abstract data store with a Table container
    And the data store has been connected to the scenario connection
    When the person discovers the data store
    Then the answer status is 200
    And the answer does not carry the code SERVICES-21070
