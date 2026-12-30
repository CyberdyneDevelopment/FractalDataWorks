@FDW-11041 @RealSqlServer @P0
Feature: A name a current grant holds is not given to another connection
  A grant holds the name of its connection, and a tenant's documents are kept on the connection of that name.
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.

  Scenario: A new connection does not take the name of a removed connection that a grant holds
    Given a tenant is granted the connection "documents" for Documents
    And the connection "documents" is removed
    When a connection "documents" is made on "elsewhere.db"
    Then the name "documents" leads to no connection
    And the save is refused because a grant for Documents holds the name

  Scenario: A renamed connection does not take the name of a removed connection that a grant holds
    Given a tenant is granted the connection "documents" for Documents
    And the connection "documents" is removed
    And a connection "archive" exists on "elsewhere.db"
    When the connection "archive" is renamed to "documents"
    Then the name "documents" leads to no connection
    And the name "archive" leads to "elsewhere.db"
    And the save is refused because a grant for Documents holds the name

  Scenario: A tenant does not take the name of a shared connection that it is granted
    Given a tenant is granted the shared connection "documents" for Documents
    When a connection "documents" is made on "elsewhere.db"
    Then the name "documents" leads to "documents.db"
    And the save is refused because another tenant has the name

  Scenario: A grant that has ended no longer holds the name
    Given a tenant is granted the connection "documents" for Documents
    And the grant has ended
    And the connection "documents" is removed
    When a connection "documents" is made on "elsewhere.db"
    Then the connection is saved
    And the name "documents" leads to "elsewhere.db"

  Scenario: A connection is not saved when the grants cannot be read
    Given the grants cannot be read
    When a connection "documents" is made on "elsewhere.db"
    Then the name "documents" leads to no connection
    And the save is refused because the grants could not be read

  Scenario: A connection is not saved by a host whose gate does not check names
    Given the gate of the host does not check names
    When a connection "documents" is made on "elsewhere.db"
    Then the name "documents" leads to no connection
    And the save is refused because names cannot be checked
