@FDW-3975 @FDW-9493 @FDW-9495 @P0 @Etl
Feature: A run that arrives is held by the rules that hold at admission and by the holds a policy keeps open
  A level that applies no evaluations takes every run. Otherwise the evaluations of the run queue are asked which rules of the Waits evaluations attached
  to the owner hold at admission, with the waiting runs of that owner; the policy of each rule that holds acts (a HoldNewRuns policy held for a time or until released opens
  its hold then), and the run is refused, naming the evaluation. A run no rule holds is still refused while a hold a policy opened on its owner is open,
  and taken once that hold has ended. A run with no tenant, or a schedule run that carries no schedule Id, cannot be asked about and is not taken.

  Scenario: A level that applies no evaluations takes the run without asking anything
    Given the rule "Full" holds
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "None"
    Then the run is taken
    And nothing was asked

  Scenario: A holding rule of the pipeline refuses the run, naming the evaluation, and its policy acts
    Given the rule "Queue full" holds
    And 2 runs of "Load" and 1 run of another pipeline wait
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is refused, naming "Queue full"
    And the evaluations were asked about the Pipeline "Load" with 2 waiting runs
    And the policy of "Queue full" acted once

  Scenario: When no rule holds and no hold is open the run is taken
    Given 1 run of "Load" waits
    When a run of "Load" arrives at the level "Server" in the mode "Own"
    Then the run is taken

  Scenario: The server is asked with every waiting run, and a schedule with its Id and only its own runs
    Given these runs wait:
      | pipeline | tenant  | schedule |
      | Load     | ours    | Nightly  |
      | other    | ours    |          |
      | other    | ours    | nightly  |
      | other    | another | Nightly  |
    When a run of "Load" arrives at the level "Server" in the mode "Own"
    Then the evaluations were asked about the Server "Server" with 4 waiting runs
    When a run of "Load" fired by the schedule "Nightly" arrives at the level "Schedule:Nightly" in the mode "Own"
    Then the evaluations were asked about the Schedule "Nightly" with 2 waiting runs

  Scenario: A hold a policy opened for a time holds runs until it ends
    Given a policy opened a hold on the Pipeline "Load" for the evaluation "Queue full" that ends in 30 minutes
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is refused, naming "Queue full"
    When 31 minutes pass
    And a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is taken

  Scenario: A hold a policy keeps until it is released holds runs until it is released
    Given a policy opened a hold on the Pipeline "Load" for the evaluation "Queue full" that lasts until it is released
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is refused, naming "Queue full"
    When the hold is released
    And a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is taken

  Scenario: A rule whose policy does not act refuses the run
    Given the rule "Queue full" holds
    And the policy of "Queue full" does not act
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the check fails with the code "WAITEVALUATION-92168"

  Scenario: A run with no tenant cannot be asked about and is not taken
    When a run of "Load" with no tenant arrives at the level "Server" in the mode "Own"
    Then the check fails, naming "Load"

  Scenario: A schedule run that carries no schedule Id cannot be asked about and is not taken
    When a run of "Load" fired by the schedule "Gone" with no schedule Id arrives at the level "Schedule:Gone" in the mode "Own"
    Then the check fails, naming "Gone"

  Scenario: Evaluations that cannot be read fail the check with their message
    Given the evaluations attached to the owner cannot be read
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the check fails, naming "cannot be read"

  @FDW-9495
  Scenario: Runs queued up to a Waits rule that holds new runs refuse the next run, and its policy acts
    Given the Pipeline "Load" states the Waits evaluation "Queue full" that holds new runs at 2 waiting runs
    And 2 runs of "Load" and 1 run of another pipeline wait
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is refused, naming "Queue full"
    And the policy of "Queue full" acted once

  @FDW-9495
  Scenario: Fewer runs queued than a Waits rule holds at take the next run
    Given the Pipeline "Load" states the Waits evaluation "Queue full" that holds new runs at 2 waiting runs
    And 1 run of "Load" waits
    When a run of "Load" arrives at the level "Pipeline:Load" in the mode "Own"
    Then the run is taken
