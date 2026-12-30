@FDW-3975 @FDW-9493 @FDW-9495 @Etl
Feature: Reporting the waiting runs of each pipeline, schedule and server to the evaluations of the run queue
  A pipeline is reported with its count; a pipeline whose waiters have drained is reported once with 0, so a rule that fires on entry can clear; a waiting
  run with no tenant is not counted; a schedule is reported by the Id the run carries; and evaluations that throw never stop the next pipeline.

  @P0
  Scenario: Each pipeline is reported with its own waiting runs and its tenant
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | our tenant |          |             |
      | Load     | our tenant |          |             |
      | Load     | our tenant |          |             |
      | Export   | our tenant |          |             |
    Then the pipelines reported are "Export, Load"
    And the pipeline "Load" was reported for our tenant, now, with waiting runs "3"
    And the pipeline "Export" was reported for our tenant, now, with waiting runs "1"

  @P0
  Scenario: A pipeline whose waiters have drained is reported once with 0
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | our tenant |          |             |
      | Load     | our tenant |          |             |
    And nothing waits, and that is reported twice
    Then the pipeline "Load" was reported for our tenant, now, with waiting runs "2, 0"

  @P0
  Scenario: A waiting run with no tenant is not counted, and no tenant is assumed
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | no tenant  |          |             |
      | Export   | our tenant |          |             |
    Then the pipelines reported are "Export"

  @P0
  Scenario: Evaluations that throw never stop the next pipeline from being reported
    Given the evaluations throw when they are told of "Load"
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | our tenant |          |             |
      | Export   | our tenant |          |             |
    Then the pipelines reported are "Export, Load"

  @P0
  Scenario: A schedule is reported by the Id the run carries, with the runs it started, and drains to 0 once
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | our tenant | Nightly  | ours        |
      | Export   | our tenant | Nightly  | ours        |
      | Export   | our tenant |          |             |
    And nothing waits, and that is reported twice
    Then the schedule "Nightly" of "our tenant" was reported by the Id "ours", now, with waiting runs "2, 0"

  @P0
  Scenario: A run that states a schedule but carries no Id is not counted for the schedule, and its pipeline still is
    When these runs wait and are reported:
      | pipeline | tenant     | schedule | schedule id |
      | Load     | our tenant | Nightly  |             |
    Then the kinds reported are "Pipeline, Server"

  @P0
  Scenario: The server is reported for each tenant with every waiting run, and a drained tenant sees the count the server still has
    When these runs wait and are reported:
      | pipeline | tenant           | schedule | schedule id |
      | Load     | our tenant       |          |             |
      | Export   | the other tenant |          |             |
      | Export   | no tenant        |          |             |
    And these runs wait and are reported:
      | pipeline | tenant           | schedule | schedule id |
      | Export   | the other tenant |          |             |
    Then the server was reported 4 times
    And the server was reported for "our tenant" with waiting runs "3, 1"
    And the server was reported for "the other tenant" with waiting runs "3, 1"

  @P0
  Scenario: Two tenants with a schedule of the same name are each reported by their own schedule Id
    When these runs wait and are reported:
      | pipeline | tenant           | schedule | schedule id |
      | Load     | our tenant       | Nightly  | ours        |
      | Export   | the other tenant | Nightly  | theirs      |
    Then the schedule "Nightly" of "our tenant" was reported by the Id "ours", now, with waiting runs "1"
    And the schedule "Nightly" of "the other tenant" was reported by the Id "theirs", now, with waiting runs "1"
