@FDW-8721
Feature: A data store planned before it is built
  A person plans a data flow before any of it exists. An abstract data store states its paths, containers and fields and has no connection: it lists and
  shows like any other store, everything that would read or write it is refused by name (DATA-21451), and it becomes real in place, under the same id,
  when it is given a connection (PATCH /datastores/{Name}/connect).

  The scenario connection is the connection of the scenario data store (FDW_SCENARIO_DATASTORE); the abstract stores each scenario makes are removed
  after it.

  Background:
    Given a person who holds datastores:write

  @FDW-8723
  Scenario: An abstract data store is made with its tree and no connection
    When the person makes an abstract data store with a Table container
    Then the answer status is 201
    And the data store is abstract and shows no connection
    And the data store holds its planned path

  @FDW-8723
  Scenario: An abstract data store that states a connection is refused
    When the person makes an abstract data store that states the scenario connection
    Then the answer status is 400
    And the answer carries the code DATAENDPOINTS-21004

  @FDW-8723
  Scenario: Discovering an abstract data store is refused by name
    Given an abstract data store with a Table container
    When the person discovers the data store
    Then the answer status is 400
    And the answer carries the code DATA-21451

  @FDW-8723
  Scenario: Connecting an abstract data store makes it real under the same id
    Given an abstract data store with a Table container
    When the person connects the data store to the scenario connection
    Then the answer status is 200
    And the data store keeps its id and is real on the scenario connection
    And the data store holds its planned path

  @FDW-8723
  Scenario: Connecting a data store that is already real is refused
    Given an abstract data store with a Table container
    And the data store has been connected to the scenario connection
    When the person connects the data store to the scenario connection
    Then the answer status is 409
    And the answer carries the code DATA-41450

  @FDW-8723
  Scenario: A container the connection's store type cannot hold refuses the connect
    Given an abstract data store with a File container
    When the person connects the data store to the scenario connection
    Then the answer status is 400
    And the data store is still abstract
