@FDW-3865 @FDW-9493 @Etl
Feature: The executor that reports a flow's components to the evaluations
  The progress the executor runs the flow with reports every component that finishes, the caller's own progress is told too, and the executor does not
  answer before the reports are made.

  @P0
  Scenario: Every component that finishes is reported before the executor answers
    Given a flow of the pipeline "load" whose components "a" and "b" finish
    And an evaluator that takes its time over each report
    When the reporting executor runs the flow
    Then the flow succeeds
    And the components "load/a" and "load/b" were reported, in that order

  @P0
  Scenario: The caller's own progress is told too
    Given a flow of the pipeline "load" whose component "a" finishes
    And an evaluator that takes its time over each report
    And the caller watches the flow's progress
    When the reporting executor runs the flow
    Then the caller was told the component "a" finished
