@FDW-3865 @FDW-4278 @FDW-9496 @P0 @Etl
Feature: The evaluation types of a run: what each judges, measures, states and attaches to
  ComponentIo judges the run of one component and attaches at a component; it measures the rows that came in, went out and were rejected, how long
  it ran and the code of the failure it ended with, and states nothing of its own. PipelineRun judges the run of a pipeline and attaches at a pipeline;
  it measures the failures in a row it counts, and states the outcomes it counts, which are required and are Failed, TimedOut or both.

  Scenario: ComponentIo judges a component's run and measures its rows, its time and its code
    When the evaluation type "ComponentIo" is read
    Then it judges "ComponentRun"
    And it measures these fields, each of its kind:
      | field      | kind     |
      | rowsIn     | Count    |
      | rowsOut    | Count    |
      | rejected   | Count    |
      | runTime    | Duration |
      | resultCode | Text     |
    And it states no configuration field of its own
    And of the kinds of subject it attaches only at "Component"

  Scenario: PipelineRun judges a pipeline's run, measures its failures in a row and states the outcomes it counts
    When the evaluation type "PipelineRun" is read
    Then it judges "PipelineRun"
    And it measures these fields, each of its kind:
      | field                   | kind  |
      | consecutiveFailures     | Count |
      | lastFailureCategory     | Text  |
      | failures                | Text  |
      | lastFailureConnectionId | Text  |
    And it states the required configuration field "Outcomes", with the choices "Failed, TimedOut"
    And of the kinds of subject it attaches only at "Pipeline"

  Scenario: ComponentIo measures only what the component's run holds, never a stand-in
    Given a component's run that took in 5 rows, passed 4 on and rejected 1, with no run time and no result code
    When the ComponentIo evaluator measures it
    Then it measured these values and no other:
      | field    | value |
      | rowsIn   | 5     |
      | rowsOut  | 4     |
      | rejected | 1     |
