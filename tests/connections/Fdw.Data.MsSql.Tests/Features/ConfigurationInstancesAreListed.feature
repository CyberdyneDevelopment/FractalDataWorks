@FDW-10717 @RealSqlServer @P0
Feature: The configuration instance routes read the marked tables of the platform store
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.
  The tables of roles and glossary terms are marked as holding configuration instances. The table of users is not.

  Background:
    Given the role "Auditor" created at "2026-11-10T06:00:00-06:00"
    And the glossary term "Margin"
    And the user "pat.doe"

  Scenario: The instances are listed
    When the configuration instances are listed
    Then the answer has 2 instances
    And the instance "Auditor" of "authz" was created at "2026-11-10T12:00:00"
    And the instance "Margin" of "catalog" has no creation time

  Scenario: A user name is not in the answer
    When the configuration instances are listed
    Then "pat.doe" is not in the answer

  Scenario: Retired versions and deleted rows are not listed
    Given a retired version "Reviewer" of the role "Auditor"
    And the deleted role "Clerk"
    When the configuration instances are listed
    Then the answer has 2 instances
    And "Reviewer" is not in the answer
    And "Clerk" is not in the answer

  Scenario Outline: One instance is read by its category and name
    When the instance "<name>" of "<category>" is read
    Then the route answers <status>

    Examples:
      | category | name     | status |
      | authz    | Auditor  | 200    |
      | catalog  | Margin   | 200    |
      | authz    | Reviewer | 404    |
      | usr      | pat.doe  | 404    |

  Scenario: A table that cannot be read fails the list
    Given the table of glossary terms is gone
    When the configuration instances are listed
    Then the route answers no list
