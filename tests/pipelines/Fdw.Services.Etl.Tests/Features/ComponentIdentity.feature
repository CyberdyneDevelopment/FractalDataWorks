Feature: A component's id across a change to its graph
  A read states each component's id, by which an evaluation is attached. A component that keeps its name keeps its id, and the evaluations of a component
  that is removed are released in the write that removes it (FDW-8120).

  Scenario: A read of a graph states each component's id
    Given a stored graph with the components "extract" and "write"
    When the stored graph is read
    Then each component read states its stored id

  Scenario: A component that keeps its name keeps its id, whatever the write states
    Given a stored graph with the components "extract" and "write"
    When a graph with the components "Extract" and "audit" is written over it, each stating an id of its own
    Then the written component "Extract" has the stored id of "extract"
    And the written component "audit" has an id that was neither stored nor stated

  Scenario: The pipeline domain asks to hear of removed components
    Given the pipeline domain with the release of component evaluations
    Then it asks to hear of removed pipeline components

  Scenario: The evaluations of removed components are released in the unit of the write
    Given the pipeline domain with the release of component evaluations
    And a unit of work over a store that holds component evaluations
    When the domain is told that two components were removed
    Then the release succeeds
    And the unit retires, marked deleted, the evaluation links of each removed component

  Scenario: Evaluations that cannot be released fail the write
    Given the pipeline domain with the release of component evaluations
    And a unit of work over a store that refuses the write
    When the domain is told that two components were removed
    Then the release fails
    And one write was tried
