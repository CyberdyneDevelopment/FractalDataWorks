@FDW-9927 @RealSqlServer
Feature: A data test suite is saved, run on a host and read back
  A suite is saved under its name and submitted; the submit answers with the run's id and the scenarios run after it, as the caller and
  in the caller's tenant. The run is read from the run record. Each scenario runs on a scratch database of the SQL Server
  FDW_TEST_MSSQL_CONNECTION names; without it each scenario is skipped and says so. Only the data set "Orders" exists.

  Scenario: Saving a suite reports its undefined steps
    When a suite is saved with a step no keyword reads
    Then the suite is saved
    And the answer holds that step's scenario, line and reason

  Scenario: Saving again updates the suite
    Given a saved suite
    When new text is saved for that suite
    Then the suite holds the new text in one current version

  Scenario: A submitted run answers before it ends and is read step by step
    Given a saved suite whose second step asks for a data set that does not exist
    And data set reads that wait
    When a run of the suite is submitted
    Then the run reads as "Running"
    When the data set reads continue
    Then the run ends as "Failed"
    And its steps read as "Passed, Failed, Skipped"
    And the reason of its failed step mentions "Quotes"

  Scenario: A submit over the limit is refused and records nothing
    Given a host that runs one data test run at once
    And a saved suite
    And data set reads that wait
    And a run of the suite that is running
    When a run of the suite is submitted
    Then the submit is refused
    And the suite has 1 recorded run

  Scenario: A host that stops ends its runs
    Given a saved suite
    And data set reads that wait
    And a run of the suite that is running
    When the host stops
    Then the run reads as "Cancelled"

  Scenario: A run is the caller's tenant's
    Given a saved suite
    And a run of the suite that has ended
    When a caller of another tenant reads the run
    Then the read fails
