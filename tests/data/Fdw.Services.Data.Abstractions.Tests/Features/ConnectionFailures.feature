@FDW-7503 @P0 @DataIntegrity
Feature: Connection failures
  A failure says which connection raised it, so a caller can tell a connection's own failure from any other. The connection is stated by its id.
  When the data layer wraps a failure with its own sentence, the failure keeps the connection and the cause's code, and the sentence is the failure's current message.
  Converted from ConnectionFailuresTests (4 tests).

  Scenario: A failure raised by a connection names that connection and keeps its code
    Given a failure with the message "login failed" and the code "MSSQL-69001"
    When the failure is stated as raised by the connection "cccccccc-0000-0000-0000-000000000001"
    Then the failure names the connection "cccccccc-0000-0000-0000-000000000001"
    And the first message of the failure has the code "MSSQL-69001"

  Scenario: A failure that no connection raised names no connection
    Given a failure with the message "login failed" and the code "MSSQL-69001"
    Then the failure names no connection

  Scenario: Wrapping a failure with the data layer's sentence keeps the connection named and the cause's code
    Given a failure with the message "login failed" and the code "MSSQL-69001"
    And the failure is stated as raised by the connection "cccccccc-0000-0000-0000-000000000001"
    When the data layer wraps the failure with the sentence "store could not be resolved" and the code "DATA-31010"
    Then the failure names the connection "cccccccc-0000-0000-0000-000000000001"
    And the first message of the failure has the code "MSSQL-69001"
    And the current message of the failure is "store could not be resolved"

  Scenario: Wrapping a failure that names no connection leaves it naming none
    Given a failure with the message "login failed" and the code "MSSQL-69001"
    When the data layer wraps the failure with the sentence "store could not be resolved" and the code "DATA-31010"
    Then the failure names no connection
