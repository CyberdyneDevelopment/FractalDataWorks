@FDW-7477 @FDW-9496
Feature: Evaluating a run
  Evaluate runs a pipeline or a component and answers what its evaluations came to. An unmet evaluation is a condition, not an error (FDW-7477). Each
  component's run is judged by the evaluations of a component's run (FDW-9496), so an evaluation that could not judge it is said in the answer.

  Scenario: An unmet evaluation is answered and the run still succeeds
    Given a flow that loads 3 rows from "source" into "sink"
    And the component "sink" has an evaluation that is not met
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the answer has the unmet rule of "load/sink"
    And no figures are left unjudged

  Scenario: Met evaluations leave nothing unmet
    Given a flow that loads 3 rows from "source" into "sink"
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the answer has no unmet rule
    And no figures are left unjudged

  Scenario: A failed component reports the code of what it called
    Given a flow that loads 3 rows from "source" into "sink"
    And what "sink" calls answers a coded failure
    And the component "sink" has an evaluation on that result code
    When the flow is run and its evaluations are collected
    Then the run fails
    And "load/sink" reported that result code
    And "load/source" reported no result code
    And the answer has the unmet rule of "load/sink"

  Scenario: An evaluation that could not judge a component's run is said, with its reason
    Given a flow that loads 3 rows from "source" into "sink"
    And the component "sink" has an evaluation that cannot judge its run, saying "fewer than 5 runs recorded"
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the answer has no unmet rule
    And the answer says "load/sink" was not judged by "history", saying "fewer than 5 runs recorded"

  Scenario: Figures that cannot be judged are said
    Given a flow that loads 3 rows from "source" into "sink"
    And the evaluations cannot be read
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the figures of "load/source" and "load/sink" are said to be unjudged

  Scenario: Figures the evaluations never answer for are said to be unjudged
    Given a flow that loads 3 rows from "source" into "sink"
    And evaluations that never answer, with 200 milliseconds to answer in
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the figures of "load/source" and "load/sink" are said to be unjudged

  Scenario: Figures the wait limit cancels are said to be unjudged
    Given a flow that loads 3 rows from "source" into "sink"
    And evaluations that stop only when cancelled, with 200 milliseconds to answer in
    When the flow is run and its evaluations are collected
    Then the run succeeds
    And the figures of "load/source" and "load/sink" are said to be unjudged

  Scenario: One component evaluated on its own reports what went through it
    Given a component that reads 3 rows, passes 2 on and rejects 1
    When the component is evaluated
    Then the evaluation succeeds
    And the answer is that every rule is met
    And the component reported 3 rows in, 2 rows out and 1 rejected
    And the component reported no result code

  @FDW-7475
  Scenario: A component whose rule is not met answers that, and it is not an error
    Given a component that reads 3 rows, passes 2 on and rejects 1
    And the component "check" has an evaluation that is not met
    When the component is evaluated
    Then the answer is that the rule of "watch" is not met
    And the evaluation succeeds

  Scenario: A component whose figures cannot be judged still succeeds and says so
    Given a component that reads 3 rows, passes 2 on and rejects 1
    And the evaluations cannot be read
    When the component is evaluated
    Then the evaluation succeeds
    And the findings say "load/check" was not judged

  Scenario: A component evaluated on its own that fails answers its failure and lists the unmet rule
    Given a component whose call answers a coded failure
    And the component "check" has an evaluation on that result code
    When the component is evaluated
    Then the evaluation fails with that code
    And the answer is a failure
    And the component reported that result code
    And the failure lists the unmet rule

  Scenario: A component evaluated on its own that its caller cancels answers the cancel and carries no findings
    Given a component whose call answers a cancel
    When the component is evaluated by a caller that has cancelled
    Then the evaluation is cancelled, not failed
    And the answer is a cancel
    And the cancel carries no findings

  Scenario: An Evaluate that is refused answers what Execute answers
    Given a graph pipeline
    When it is evaluated with options that carry no execution id
    Then the evaluation fails saying there is no execution id
    And the failure lists no unmet rule
