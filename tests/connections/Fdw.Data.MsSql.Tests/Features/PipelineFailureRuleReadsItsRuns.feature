@FDW-10524 @RealSqlServer @P0
Feature: The failure rule reads what a pipeline's runs recorded
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.
  Each run fails in the request processor, and its events are read back with the execution tracker.

  Scenario Outline: A failure of a category
    Given a run that failed with the code "<code>"
    When the failure rule reads the runs
    Then <counted> of the runs count as failures
    And the last run is read with the category "<category>", the code "<code>" and its connection

    Examples:
      | code       | category        | counted |
      | ETL-20001  | Validation      | 1       |
      | ETL-90001  | Internal        | 1       |
      | ETL-70001  | Dependency      | 0       |
      | ETL-80001  | Transient       | 0       |
      | ETL-110001 | GatewayTimeout  | 0       |
      | ETL-120001 | Refused         | 0       |
      | ETL-150001 | TooManyRequests | 0       |

  Scenario: A failure with no code
    Given a run that failed with no code
    When the failure rule reads the runs
    Then 1 of the runs count as failures
    And the last run is read with no category, no code and no connection

  Scenario: A connection cannot be reached for three runs in a row
    Given a run that failed with the code "ETL-70001"
    And a run that failed with the code "ETL-70001"
    And a run that failed with the code "ETL-70001"
    When the failure rule reads the runs
    Then 0 of the runs count as failures

  @FDW-10835
  Scenario: Two tenants with a pipeline of the same name
    Given a run that failed with the code "ETL-20001"
    And a run of another tenant's pipeline of the same name that failed with the code "ETL-90001"
    When the failure rule reads the runs
    Then 1 of the runs count as failures
    And the last run is read with the category "Validation", the code "ETL-20001" and its connection
    And for the other tenant only its own runs are read

  Scenario: The record of a disable
    Given a run that failed with the code "ETL-20001"
    And a run that failed with the code "ETL-90001"
    And the failure rule disabled the pipeline for "consecutiveFailures >= 2" after the runs
    When the record of the disable is read
    Then it has 2 failures in a row, the reason "consecutiveFailures >= 2" and the runs, newest first

  Scenario: A run that disabled no pipeline
    Given a run that failed with the code "ETL-20001"
    When the record of the disable is read
    Then there is no record of a disable
