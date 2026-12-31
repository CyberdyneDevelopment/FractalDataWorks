@FDW-7503 @P0 @DataIntegrity
Feature: Connection failures
  A failure says which connection raised it, so a caller can tell a connection's own failure from any other. The connection is stated by its id.
  When the data layer wraps a failure with its own sentence, the failure keeps the connection and the cause's code, and the sentence is the failure's current message.
  Converted from ConnectionFailuresTests (4 tests). The 2.0 line adds the cancel and wrap cases of FDW-6064 (5): a cancel is not a failure, so no connection is blamed for it.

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

  @FDW-6064
  Scenario: A cancel is never stated as raised by a connection
    Given a cancel with the message "stopped by its caller"
    When the failure is stated as raised by the connection "cccccccc-0000-0000-0000-000000000001"
    Then the result is a cancel
    And the failure names no connection

  @FDW-6064
  Scenario: A cancel that carries a connection id is still not attributed to it
    Given a cancel with the message "stopped by its caller"
    And the result carries the connection id "cccccccc-0000-0000-0000-000000000001" as a detail
    Then the failure names no connection

  @FDW-6064
  Scenario: Wrapping a cancel with the data layer's sentence keeps it a cancel, with the sentence last
    Given a cancel with the message "stopped by its caller"
    When the data layer wraps the failure with the sentence "store could not be resolved" and the code "DATA-31010"
    Then the result is a cancel
    And the result has no failure code
    And the current message of the failure is "store could not be resolved"

  @FDW-6064
  Scenario: Wrapping a failure keeps the cause's code and details
    Given a failure with the message "login failed" and the code "MSSQL-50001"
    And the result carries the detail "a" with the value 1
    When the data layer wraps the failure with the sentence "store could not be resolved" and the code "DATA-31010"
    Then the result is a failure, not a cancel
    And the result carries the detail "a" with the value 1
    And the failure has 2 messages

  @FDW-6064
  Scenario: Wrapping a lookup that gave nothing is a failure
    Given a lookup that gave nothing
    When the data layer wraps the failure with the sentence "store could not be resolved" and the code "DATA-31010"
    Then the result is a failure, not a cancel
    And the current message of the failure is "store could not be resolved"
