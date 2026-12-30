@FDW-3864 @FDW-9493 @Etl
Feature: A DisablePipeline policy disables the pipeline whose rule fired
  The pipeline is disabled and marked with the time and the run, and the rule's reason is recorded on the run with the failures it counted. A pipeline
  already disabled is left alone; a firing with no run or no counted failures disables nothing.

  @P0
  Scenario: The pipeline is disabled, marked, and the reason recorded on the run
    Given the enabled pipeline "Orders"
    When a DisablePipeline policy fires on a run of "Orders" that counted failures "3, 2 and 1" minutes ago
    Then the policy has acted
    And "Orders" is disabled, marked with the time and the run
    And the run's record states "Orders", 3 failures and the reason "consecutiveFailures >= 3"

  @P0
  Scenario: A pipeline that is already disabled is left alone
    Given the disabled pipeline "Orders"
    When a DisablePipeline policy fires on a run of "Orders" that counted failures "1" minutes ago
    Then the policy has acted
    And nothing is saved and nothing is recorded on the run

  @P0
  Scenario: A record that cannot be written still disables the pipeline and fails the policy
    Given the enabled pipeline "Orders"
    And the run's record refuses the write
    When a DisablePipeline policy fires on a run of "Orders" that counted failures "1" minutes ago
    Then the policy has failed
    And "Orders" is disabled, marked with the time and the run

  @P0
  Scenario: A save that is refused fails the policy
    Given the enabled pipeline "Orders"
    And the save of the pipeline is refused
    When a DisablePipeline policy fires on a run of "Orders" that counted failures "1" minutes ago
    Then the policy has failed

  @P0
  Scenario: A firing with no run disables nothing
    Given the enabled pipeline "Orders"
    When a DisablePipeline policy fires on "Orders" with no run, counting failures "1" minutes ago
    Then the policy has failed
    And nothing is saved and nothing is recorded on the run

  @P0
  Scenario: A firing that carries no counted failures disables nothing
    Given the enabled pipeline "Orders"
    When a DisablePipeline policy fires on a run of "Orders" that carries no counted failures
    Then the policy has failed
    And nothing is saved and nothing is recorded on the run
