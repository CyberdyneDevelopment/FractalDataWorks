@FDW-7493 @P1 @Etl
Feature: Process configuration messages
  A message about a process configuration says whether it is invalid or missing, and its text is built from the arguments the caller gives. Each message has an id, a name, a severity, a code and a default text for when nothing is stated.
  In the Examples, "no value" means the argument is not given. Converted from ProcessConfigurationInvalidMessageTests and ProcessConfigurationMissingMessageTests (8 tests).

  Scenario: An invalid configuration message with nothing stated carries its default id, severity, code and text
    When an invalid configuration message is raised with nothing stated
    Then the message has the id 2001 and the name "ProcessConfigurationInvalid"
    And the message has the severity "Error" and the code "EXEC_CONFIG_INVALID"
    And the message text is "Process configuration is invalid"
    And the message originates in "Execution"

  Scenario Outline: An invalid configuration message states the process type, and the details and the process when they are given
    When an invalid configuration message is raised for the process "<process>", the process type "<type>" and the details "<details>"
    Then the message text is "<text>"

    Examples:
      | situation                                | process  | type | details                | text                                                                             |
      | the process type alone                   | no value | ETL  | no value               | Configuration is invalid for process type: ETL                                   |
      | the process type and the details         | no value | ETL  | Missing required field | Configuration is invalid for process type: ETL, details: Missing required field  |
      | the process, process type and details    | proc-123 | ETL  | Invalid timeout        | Configuration is invalid for process: proc-123 (type: ETL), details: Invalid timeout |

  Scenario: A missing configuration message with nothing stated carries its default id, severity, code and text
    When a missing configuration message is raised with nothing stated
    Then the message has the id 2002 and the name "ProcessConfigurationMissing"
    And the message has the severity "Error" and the code "EXEC_CONFIG_MISSING"
    And the message text is "Required process configuration is missing"
    And the message originates in "Execution"

  Scenario Outline: A missing configuration message states the process type, and what is missing and the process when they are given
    When a missing configuration message is raised for the process "<process>", the process type "<type>" and the details "<details>"
    Then the message text is "<text>"

    Examples:
      | situation                                | process  | type     | details          | text                                                                                          |
      | the process type alone                   | no value | DataSync | no value         | Required configuration is missing for process type: DataSync                                  |
      | the process type and what is missing     | no value | DataSync | ConnectionString | Required configuration is missing for process type: DataSync, missing: ConnectionString       |
      | the process, process type and missing    | proc-456 | DataSync | TargetDatabase   | Required configuration is missing for process: proc-456 (type: DataSync), missing: TargetDatabase |
