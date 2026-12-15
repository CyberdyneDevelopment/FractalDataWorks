@FDW-7493 @P1 @Etl
Feature: Process messages
  A message about one process says what happened to it, and its text is built from the arguments the caller gives. Each message has an id, a name, a severity, a code and a default text for when nothing is stated.
  In the Examples, "no value" means the argument is not given. Converted from ProcessExecutionFailedMessageTests, ProcessTimeoutMessageTests, ProcessCancellationRequestedMessageTests and ProcessStateTransitionFailedMessageTests (16 tests).

  Scenario: A process failure message with nothing stated carries its default id, severity, code and text
    When a process failure message is raised with nothing stated
    Then the message has the id 1001 and the name "ProcessExecutionFailed"
    And the message has the severity "Error" and the code "EXEC_PROCESS_FAILED"
    And the message text is "Process execution failed"
    And the message originates in "Execution"

  Scenario Outline: A process failure message states the process, and the operation and error when they are given
    When a process failure message is raised for the process "<process>", the operation "<operation>" and the error "<error>"
    Then the message text is "<text>"

    Examples:
      | situation                          | process  | operation | error           | text                                                                          |
      | the process alone                  | proc-700 | no value  | no value        | Process execution failed for process: proc-700                                |
      | the process and the error          | proc-701 | no value  | Connection lost | Process execution failed for process: proc-701 with error: Connection lost    |
      | the process, operation and error   | proc-702 | Export    | Disk full       | Process execution failed for process: proc-702, operation: Export with error: Disk full |

  Scenario: A process timeout message with nothing stated carries its default id, severity, code and text
    When a process timeout message is raised with nothing stated
    Then the message has the id 1002 and the name "ProcessTimeout"
    And the message has the severity "Warning" and the code "EXEC_PROCESS_TIMEOUT"
    And the message text is "Process operation timed out"
    And the message originates in "Execution"

  Scenario Outline: A process timeout message states the process, and the operation and the seconds when they are given
    When a process timeout message is raised for the process "<process>", the operation "<operation>" and the timeout in seconds "<seconds>"
    Then the message text is "<text>"

    Examples:
      | situation                              | process  | operation | seconds  | text                                                                         |
      | the process alone                      | proc-900 | no value  | no value | Process operation timed out for process: proc-900                            |
      | the process and the seconds            | proc-901 | no value  | 30       | Process operation timed out for process: proc-901 after 30 seconds           |
      | the process, operation and the seconds | proc-902 | Query     | 60       | Process operation 'Query' timed out for process: proc-902 after 60 seconds   |

  Scenario: A process cancellation message with nothing stated carries its default id, severity, code and text
    When a process cancellation message is raised with nothing stated
    Then the message has the id 1003 and the name "ProcessCancellationRequested"
    And the message has the severity "Information" and the code "EXEC_PROCESS_CANCELLATION_REQUESTED"
    And the message text is "Process cancellation requested"
    And the message originates in "Execution"

  Scenario Outline: A process cancellation message states the process, and the operation and the reason when they are given
    When a process cancellation message is raised for the process "<process>", the operation "<operation>" and the reason "<reason>"
    Then the message text is "<text>"

    Examples:
      | situation                          | process  | operation | reason           | text                                                                                              |
      | the process alone                  | proc-600 | no value  | no value         | Process cancellation requested for process: proc-600                                              |
      | the process and the reason         | proc-601 | no value  | User requested   | Process cancellation requested for process: proc-601, reason: User requested                      |
      | the process, operation and reason  | proc-602 | Import    | Timeout imminent | Process cancellation requested for process: proc-602, operation: Import, reason: Timeout imminent |

  Scenario: A process state transition failure message with nothing stated carries its default id, severity, code and text
    When a process state transition failure message is raised with nothing stated
    Then the message has the id 1004 and the name "ProcessStateTransitionFailed"
    And the message has the severity "Error" and the code "EXEC_STATE_TRANSITION_FAILED"
    And the message text is "Process state transition failed"
    And the message originates in "Execution"

  Scenario Outline: A process state transition failure message states the process, and the states and the reason when they are given
    When a process state transition failure message is raised for the process "<process>", the state it was in "<from>", the state it was to enter "<to>" and the reason "<reason>"
    Then the message text is "<text>"

    Examples:
      | situation                          | process  | from      | to        | reason               | text                                                                                                      |
      | the process alone                  | proc-800 | no value  | no value  | no value             | Process state transition failed for process: proc-800                                                     |
      | the process and the two states     | proc-801 | Running   | Completed | no value             | Process state transition failed for process: proc-801 from 'Running' to 'Completed'                       |
      | the process, the states and reason | proc-802 | Pending   | Running   | Resource unavailable | Process state transition failed for process: proc-802 from 'Pending' to 'Running': Resource unavailable   |
