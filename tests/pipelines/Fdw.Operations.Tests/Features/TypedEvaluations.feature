@FDW-7476 @FDW-7464 @P1 @CoreFramework
Feature: Typed evaluations
  An evaluation can be seen as one kind of subject whose rules all fire one escalation action, so a caller that needs "a pipeline's StopRun evaluation" is given only that.
  The view is made by EvaluationDefinitions.As, which checks both when it is made and refuses with the evaluation, and the rule, named.

  Scenario: An evaluation of a pipeline whose rules all stop a run is seen as a pipeline StopRun evaluation
    Given a Pipeline evaluation named "NightlyFailures" with these rules
      | fires   |
      | StopRun |
      | StopRun |
    When it is seen as a pipeline evaluation that stops a run
    Then the view is made
    And the view is a pipeline evaluation that stops a run
    And the view keeps the name "NightlyFailures" and its 2 rules

  Scenario: An evaluation of another kind of subject is refused
    Given a Component evaluation named "RowsRejected" with these rules
      | fires   |
      | StopRun |
    When it is seen as a pipeline evaluation that stops a run
    Then the view is refused with the code "EvaluationSubjectKindMismatch" naming the evaluation "RowsRejected"

  Scenario: An evaluation that mixes actions is refused as a StopRun evaluation, naming the first rule that fires another action
    Given a Pipeline evaluation named "NightlyFailures" with these rules
      | fires           |
      | StopRun         |
      | Alert           |
      | DisablePipeline |
    When it is seen as a pipeline evaluation that stops a run
    Then the view is refused with the code "EvaluationRuleInvalid" naming the evaluation "NightlyFailures" and the rule 2

  Scenario: An evaluation whose rules all alert is seen as a pipeline Alert evaluation and not as a StopRun one
    Given a Pipeline evaluation named "NightlyFailures" with these rules
      | fires |
      | Alert |
    When it is seen as a pipeline evaluation that alerts
    Then the view is made
    And the view keeps the name "NightlyFailures" and its 1 rules

  Scenario: An evaluation whose rules all continue is seen as a pipeline Continue evaluation, and Continue escalates nothing
    Given a Pipeline evaluation named "NightlyCheck" with these rules
      | fires    |
      | Continue |
    When it is seen as a pipeline evaluation that continues
    Then the view is made
    And the view keeps the name "NightlyCheck" and its 1 rules
    And the Continue policy asks for no escalation policy, no notification rules and does not act on a run
