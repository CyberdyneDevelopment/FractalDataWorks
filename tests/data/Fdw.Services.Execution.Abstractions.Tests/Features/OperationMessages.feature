@FDW-7493 @P1 @Etl
Feature: Operation messages
  A message about one operation says what happened to it, and its text is built from the arguments the caller gives. Each message has an id, a name, a severity, a code and a default text for when nothing is stated.
  In the Examples, "no value" means the argument is not given. Converted from OperationExecutionFailedMessageTests, OperationExecutionCompletedMessageTests, OperationExecutionStartedMessageTests and OperationNotSupportedMessageTests (16 tests).

  Scenario: An operation failure message with nothing stated carries its default id, severity, code and text
    When an operation failure message is raised with nothing stated
    Then the message has the id 3004 and the name "OperationExecutionFailed"
    And the message has the severity "Error" and the code "EXEC_OPERATION_FAILED"
    And the message text is "Operation execution failed"
    And the message originates in "Execution"

  Scenario Outline: An operation failure message states the operation, and the error and the process when they are given
    When an operation failure message is raised for the operation "<operation>", the process "<process>" and the error "<error>"
    Then the message text is "<text>"

    Examples:
      | situation                          | operation | process  | error            | text                                                                    |
      | the operation alone                | Validate  | no value | no value         | Operation 'Validate' execution failed                                   |
      | the operation and the error        | Parse     | no value | Invalid format   | Operation 'Parse' execution failed: Invalid format                      |
      | the operation, process and error   | Execute   | proc-202 | Timeout exceeded | Operation 'Execute' execution failed for process: proc-202: Timeout exceeded |

  Scenario: An operation completion message with nothing stated carries its default id, severity, code and text
    When an operation completion message is raised with nothing stated
    Then the message has the id 3003 and the name "OperationExecutionCompleted"
    And the message has the severity "Information" and the code "EXEC_OPERATION_COMPLETED"
    And the message text is "Operation execution completed successfully"
    And the message originates in "Execution"

  Scenario Outline: An operation completion message states the operation, and the process and the duration when they are given
    When an operation completion message is raised for the operation "<operation>", the process "<process>" and the duration in milliseconds "<duration>"
    Then the message text is "<text>"

    Examples:
      | situation                              | operation | process  | duration | text                                                                    |
      | the operation alone                    | Extract   | no value | no value | Operation 'Extract' completed successfully                              |
      | the operation and the process          | Transform | proc-789 | no value | Operation 'Transform' completed successfully for process: proc-789      |
      | the operation, process and duration    | Load      | proc-101 | 1500     | Operation 'Load' completed successfully for process: proc-101 in 1500ms |

  Scenario: An operation start message with nothing stated carries its default id, severity, code and text
    When an operation start message is raised with nothing stated
    Then the message has the id 3002 and the name "OperationExecutionStarted"
    And the message has the severity "Information" and the code "EXEC_OPERATION_STARTED"
    And the message text is "Operation execution started"
    And the message originates in "Execution"

  Scenario Outline: An operation start message states the operation, and the process and the process type when they are given
    When an operation start message is raised for the operation "<operation>", the process "<process>" and the process type "<type>"
    Then the message text is "<text>"

    Examples:
      | situation                                | operation  | process  | type        | text                                                                             |
      | the operation alone                      | Initialize | no value | no value    | Operation 'Initialize' execution started                                         |
      | the operation and the process            | Process    | proc-303 | no value    | Operation 'Process' execution started for process: proc-303                      |
      | the operation, process and process type  | Cleanup    | proc-404 | Maintenance | Operation 'Cleanup' execution started for process: proc-404 (type: Maintenance) |

  Scenario: An operation not supported message with nothing stated carries its default id, severity, code and text
    When an operation not supported message is raised with nothing stated
    Then the message has the id 3001 and the name "OperationNotSupported"
    And the message has the severity "Error" and the code "EXEC_OPERATION_NOT_SUPPORTED"
    And the message text is "Operation is not supported"
    And the message originates in "Execution"

  Scenario Outline: An operation not supported message states the operation, and the process type and the process when they are given
    When an operation not supported message is raised for the operation "<operation>", the process "<process>" and the process type "<type>"
    Then the message text is "<text>"

    Examples:
      | situation                                | operation | process  | type      | text                                                                    |
      | the operation alone                      | CustomOp  | no value | no value  | Operation 'CustomOp' is not supported                                   |
      | the operation and the process type       | Rollback  | no value | SimpleJob | Operation 'Rollback' is not supported by process type: SimpleJob        |
      | the operation, process and process type  | Resume    | proc-505 | BatchJob  | Operation 'Resume' is not supported by process: proc-505 (type: BatchJob) |
