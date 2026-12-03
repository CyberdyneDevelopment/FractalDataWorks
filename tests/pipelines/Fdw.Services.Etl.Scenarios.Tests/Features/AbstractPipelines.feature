@FDW-8721
Feature: A pipeline planned before its steps are built
  A person plans a data flow before any of it exists. An abstract pipeline is a graph pipeline with no components that states what it will read and what
  it will write: a data set, a data store or a container, named by name, abstract or external. Starting it is refused by name (PIPELINERUNS-20833)
  before a run is recorded, and it becomes real under the same id in the save that gives it components, which states no intended flows.

  The targets need not exist: the scenarios name a data store and a data set that are nowhere. Giving it components reads the run's data store
  (FDW_SCENARIO_DATASTORE); nothing is run.

  Background:
    Given a person who may write pipelines

  @FDW-8724
  Scenario: An abstract pipeline states what it reads and writes
    When the person makes an abstract pipeline that reads the data store "PlannedOrders" and writes the data set "PlannedSummary"
    Then the pipeline answer is 201
    And the pipeline is abstract and states 2 intended flows
    And reading the pipeline's graph shows the same 2 intended flows

  @FDW-8724
  Scenario: A graph with no components and no intended flows is refused
    When the person makes a graph pipeline that has no components and states no intended flows
    Then the pipeline answer is 400

  @FDW-8724
  Scenario: Starting an abstract pipeline is refused by name and records no run
    Given an abstract pipeline that reads the data store "PlannedOrders" and writes the data set "PlannedSummary"
    When the person starts the pipeline
    Then the pipeline answer is 400
    And the pipeline answer carries the code "PIPELINERUNS-20833"

  @FDW-8724
  Scenario: A flow is added to an abstract pipeline and removed again
    Given an abstract pipeline that reads the data store "PlannedOrders" and writes the data set "PlannedSummary"
    When the person adds a flow that reads the container "Orders" of the path "dbo" of the data store "PlannedOrders"
    Then the pipeline answer is 201
    And the pipeline is abstract and states 3 intended flows
    When the person removes that flow
    Then the pipeline answer is 204
    And the pipeline is abstract and states 2 intended flows

  @FDW-8724
  Scenario: A flow that names what its kind does not take is refused
    Given an abstract pipeline that reads the data store "PlannedOrders" and writes the data set "PlannedSummary"
    When the person adds a flow that reads a data store and names a container as well
    Then the pipeline answer is 400

  @FDW-8724
  Scenario: Intended flows beside components are refused
    When the person makes a pipeline that has one component and states an intended flow
    Then the pipeline answer is 400

  @FDW-8724
  Scenario: Giving an abstract pipeline its components makes it real under the same id
    Given an abstract pipeline that reads the data store "PlannedOrders" and writes the data set "PlannedSummary"
    When the person replaces the graph with one component and no intended flows
    Then the pipeline answer is 200
    And the pipeline keeps its id and is real with no intended flows
