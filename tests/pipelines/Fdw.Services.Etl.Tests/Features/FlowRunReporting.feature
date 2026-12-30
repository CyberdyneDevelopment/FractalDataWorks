@FDW-1602 @FDW-2060 @FDW-2176 @FDW-3784 @FDW-3880 @FDW-9639 @Etl
Feature: What a run's executor measures and what its steps report
  The executor measures each component of a flow: when it started and ended and whether it succeeded (FDW-1602). The steps of a tracked run are
  reported as stages, a step inside another under it; a level is recorded as one record for each stage number (FDW-2060). A step that fails is
  reported failed, a flow the caller cancels is closed cancelled and not failed (FDW-3784), and a flow stopped with the host leaves its record open
  (FDW-3880). The run makes each step's id and names it in every report of the step (FDW-9639). An untracked run reports nothing. Lists in this
  feature are separated by " | ".

  @P0
  Scenario: The executor reports when each component started and ended and that it succeeded
    When the executor runs a source "src" of 6 rows in batches of 2 into a sink "dst"
    Then the executed flow succeeded
    And the executor reported the components "dst | src"
    And every component the executor reported succeeded and ended no earlier than it started

  @P0
  Scenario: A component of a later stage starts after the earlier stage ended
    When the executor runs the sources "A" and "B" into the sinks "first" and "second", in stages 1 and 2
    Then the executed flow succeeded
    And the component "B" started no earlier than the component "A" ended

  @P0
  Scenario: Each step of a tracked run is reported, and a step inside another is reported under it
    When a tracked run runs the step "outer", which runs the step "inner"
    Then the reported run succeeded
    And the reporter was told "start outer under run | start inner under outer | finish ok | finish ok"

  @P0
  Scenario: A failed step is reported failed, and the run is still failed
    When a tracked run runs the step "load", which fails
    Then the reported run failed
    And the reporter was told "start load under run | finish failed"

  @P0
  Scenario: A flow that fails is still reported with its components, and then fails the step
    When a tracked run runs a flow whose component "boom", between a source and a sink, fails
    Then the reported run failed
    And the reporter was told "start No stage under run | flow 3 | finish failed"

  @P0
  Scenario: A flow the caller cancels closes its stage Cancelled, not Failed
    When a tracked run runs a flow whose source waits, and the caller cancels the run
    Then the reported run was cancelled
    And the reporter was told "start No stage under run | flow 2 | cancelled"

  @P0
  Scenario: A flow stopped with the host writes what it did and leaves its stage record open
    When a tracked run runs a flow whose source waits, and the host stops the run
    Then the reported run was cancelled
    And the reporter was told "start No stage under run | flow 2"

  @P0
  Scenario: A run that is not tracked reports nothing and runs as before
    When an untracked run runs the step "load"
    Then the reported run succeeded

  @P0
  Scenario: A data flow step hands its report to the reporter under its stage record
    When a tracked run runs a flow of a source of 4 rows into a sink
    Then the reported run succeeded
    And the reporter was told "start No stage under run | flow 2 | finish ok"

  @P0
  Scenario: A level is recorded as one record for each stage number, with the events of its components
    When a tracked run runs the sources "A" and "B" into the sinks "first" and "second", in stages 1 and 2
    Then the reported run succeeded
    And the records started are "Stage 1 | Stage 2"
    And every record started is at the top of the run
    And the records' flows are "Stage 1: A,first | Stage 2: B,second"

  @P0
  Scenario: Components with no stage are the record "No stage", and an action is recorded under its own stage
    When a tracked run runs a source into a sink with no stage, and the action "act" in stage 1
    Then the reported run succeeded
    And the records started are "No stage | Stage 1 | act"
    And the record "act" is under the record "Stage 1"
    And the records' flows are "No stage: dst,src | Stage 1: act"

  @P0
  Scenario: A round of a loop is numbered under the loop, not named for it
    When a tracked run runs the loop "loop" from 1 to 2 over the step "inner"
    Then the reported run succeeded
    And the records started are "loop | Round 1 | inner | Round 2 | inner"
    And every record "Round" starts with is under the record "loop"
    And each record "inner" is under the round before it
