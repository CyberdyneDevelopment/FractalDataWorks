@FDW-9493
Feature: The policy routes on a running host
  A policy is a configured thing with an Id, a name and a type; a rule of an evaluation refers to it by Id. These scenarios make policies through
  /policies, read them back, change and delete them, and ask which policies a rule of an evaluation type may fire. Every scenario removes what it made.

  Scenario: A policy is made, read back whole and listed
    Given a "PauseSchedule" policy "pause" of the kind "UntilEnabled"
    When the policy "pause" is read
    Then the policy "pause" reads back as type "PauseSchedule" with the pause kind "UntilEnabled" and no minutes
    And the list of the scenario's policies holds "pause"

  Scenario: A policy's configuration is changed, and its type is not
    Given a "PauseSchedule" policy "pause" of the kind "UntilEnabled"
    When the policy "pause" is changed to pause for 30 minutes
    Then the policy route answered 200
    And the policy "pause" reads back as type "PauseSchedule" with the pause kind "ForDuration" and 30 minutes
    When the policy "pause" is changed to the type "StopRun"
    Then the policy route answered 400 with the code "OPS-20030"

  Scenario: The types say what each acts on and when
    When the policy types are read
    Then the type "HoldNewRuns" acts "AtAdmission" on "RunQueue"
    And the type "StopRun" acts "OnFire" on "PipelineRun, ComponentRun"

  Scenario: Only the policies a rule of the evaluation type may fire are listed for it
    Given a "StopRun" policy "stop"
    And a "PauseSchedule" policy "pause" of the kind "UntilEnabled"
    When the scenario's policies are listed for the evaluation type "PipelineRun"
    Then the listed policies are "stop"

  Scenario: A rule whose policy cannot act on what its evaluation judges is refused
    Given a "PauseSchedule" policy "pause" of the kind "UntilEnabled"
    When an evaluation "runs" of the type "PipelineRun" is made whose rule fires the policy "pause"
    Then the policy route answered 400 with the code "OPS-20023"

  Scenario: A policy a rule refers to says where it is used and is not deleted
    Given a "StopRun" policy "stop"
    And an evaluation "runs" of the type "PipelineRun" is made whose rule fires the policy "stop"
    When the usages of the policy "stop" are read
    Then the policy "stop" is used by rule 1 of the evaluation "runs"
    When the policy "stop" is deleted
    Then the policy route answered 409 with the code "OPS-41010"

  Scenario: A policy no rule refers to is deleted and is then not found
    Given a "StopRun" policy "stop"
    When the policy "stop" is deleted
    Then the deletion was taken
    When the policy "stop" is read
    Then the policy route answered 404 with the code "OPS-31010"
    When the policy "stop" is deleted
    Then the policy route answered 404 with the code "OPS-31010"

  Scenario: A policy with no hold open releases none, and the open holds are read
    Given a "HoldNewRuns" policy "hold" of the kind "UntilReleased"
    When the holds of the policy "hold" are released
    Then the policy route answered 200
    And the release ended 0 holds
    When the open holds are read
    Then no open hold is of the policy "hold"
