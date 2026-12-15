@FDW-9496 @P0 @Etl
Feature: A StopRun rule of a component's evaluation stops the run it judged, and the answer states the policy that fired
  A component's run is judged by the real runner of the evaluations of a component's run, over a ComponentIo evaluation whose rule fires a StopRun
  policy. The policy stops the run the component ran in, giving the rule's reason, and what fired states the policy by its Id, name and type.

  Scenario: A rule that holds stops the run and states its policy
    Given a run held by this host
    And the component "check" has the ComponentIo evaluation "rows" that stops the run when it passes on fewer than 2 rows
    And the held run's component reads 3 rows, passes 1 on and rejects 2
    When the component is evaluated in the held run
    Then what fired is "rows", rule 1, of the policy "stop-the-run" of the type "StopRun"
    And the held run was stopped for its evaluation, giving the reason of rule 1 of "rows"

  Scenario: A rule that does not hold leaves the run running and nothing fired
    Given a run held by this host
    And the component "check" has the ComponentIo evaluation "rows" that stops the run when it passes on fewer than 2 rows
    And the held run's component reads 3 rows, passes 3 on and rejects 0
    When the component is evaluated in the held run
    Then nothing fired
    And the held run was not stopped
