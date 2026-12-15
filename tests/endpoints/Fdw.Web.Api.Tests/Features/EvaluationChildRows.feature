@FDW-9492 @P0 @Configuration
Feature: Every child row of an evaluation's configuration has a table the save and the read can find
  An evaluation type can keep child rows under its configuration: a DateWindow's days, a PipelineRun's outcomes, an in-reference-set evaluation's allowed values.
  The save and the read find a typed child collection's table through the ConfigurationCommands option of its element type; without one, the evaluation fails
  NoChildCommandForType on every read and save. This walks the generated mappers of every evaluation configuration the host knows, the list the provider walks.

  Scenario: Every typed child collection of an evaluation configuration has a registered command
    Then every typed child collection of an evaluation configuration has a registered command

  Scenario Outline: The walk reaches each evaluation type's own child rows
    Then the walk of evaluation child collections reaches "<collection>"

    Examples:
      | collection                                                                                      |
      | DateWindowEvaluationConfiguration.Days -> DateWindowEvaluationDayConfiguration                  |
      | PipelineRunEvaluationConfiguration.Outcomes -> PipelineRunEvaluationOutcomeConfiguration        |
      | QualityInReferenceSetEvaluationConfiguration.Values -> QualityInReferenceSetEvaluationValueConfiguration |
