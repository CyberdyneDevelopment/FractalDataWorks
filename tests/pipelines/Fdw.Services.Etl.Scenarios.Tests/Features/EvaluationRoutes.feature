@FDW-9499 @FDW-9546 @FDW-9548 @FDW-9500 @FDW-9501 @FDW-9502
Feature: The evaluation routes on a running host
  An evaluation is made with its type's own configuration and its rules, read back whole, replaced, turned off and deleted through the API. The Date and
  DateWindow types (FDW-9500) are made and read back with each kind of member they state, and refused with their own codes. Its rules are
  children of the evaluation's own row, so a replace keeps the evaluation and writes its rules anew. A configuration its type cannot read, a replace that
  changes the type and an attachment at a kind its type is not attached at are refused, each with its code. Turning an evaluation off needs the right to
  write evaluations, and a person who may only read them is told which permission it lacks. Every scenario makes what it uses
  and removes it.

  Background:
    Given a "StopRun" policy that the scenario's rules fire

  @cascade
  Scenario: An evaluation is made with its configuration and rules, read back whole, replaced, and deleted
    When the evaluation "runs" of the type "PipelineRun" is made counting "Failed, TimedOut" with rules at 3, 5 failures in a row
    Then the evaluation route answered 201
    And the evaluation "runs" reads back counting "Failed, TimedOut" with rules at 3, 5 failures in a row
    When the evaluation "runs" is replaced counting "Failed" with rules at 4 failures in a row
    Then the evaluation route answered 200
    And the evaluation "runs" reads back counting "Failed" with rules at 4 failures in a row
    When the evaluation "runs" is deleted
    Then the evaluation "runs" is not found, with the code "OPS-31003"

  @configuration-refused
  Scenario: A configuration member the type does not take is refused, stating the member
    When the evaluation "runs" of the type "PipelineRun" is made with the configuration:
      """
      {"outcomes":["Failed"],"window":3}
      """
    Then the evaluation route answered 400 with the code "OPS-20020"
    And the answer states "window"

  @type-change-refused
  Scenario: A replace that changes the evaluation's type is refused, and the evaluation stays as it was
    Given the evaluation "runs" of the type "PipelineRun" is made counting "Failed" with rules at 3 failures in a row
    When the evaluation "runs" is replaced by a "ComponentIo" evaluation
    Then the evaluation route answered 400 with the code "OPS-20030"
    And the evaluation "runs" reads back counting "Failed" with rules at 3 failures in a row

  @subject-kinds
  Scenario: The kinds of subject list the evaluation types that can be attached at each
    When the kinds of subject are read
    Then the kind "Pipeline" lists the type "PipelineRun"
    And the kind "Component" lists the type "ComponentIo"
    And the kind "Component" does not list the type "PipelineRun"
    And the kind "Connection" lists the type "Date"
    And the kind "Pipeline" lists the type "DateWindow"
    And the kind "Connection" lists the type "HclLcl"
    And the kind "Component" lists the type "HclLcl"
    And the kind "Pipeline" lists the type "ExecutionMonitor"
    And the kind "Schedule" lists the type "ExecutionMonitor"
    And the kind "Component" does not list the type "ExecutionMonitor"

  @enabled
  Scenario: An evaluation is turned off without restating its configuration, and reads back as it was
    Given the evaluation "runs" of the type "PipelineRun" is made counting "Failed" with rules at 3 failures in a row
    When the evaluation "runs" is turned off
    Then the evaluation route answered 200
    And the evaluation "runs" reads back turned off
    And the evaluation "runs" reads back counting "Failed" with rules at 3 failures in a row

  @enabled-refused
  Scenario: A person of the same tenant who may only read evaluations cannot turn one off, and is told the permission it lacks
    Given the evaluation "runs" of the type "PipelineRun" is made counting "Failed" with rules at 3 failures in a row
    When a person of the same tenant who may only read evaluations turns the evaluation "runs" off
    Then the evaluation route answered 403 with the code "RESTENDPOINTS-101000"
    And the answer states "evaluations:write"
    And the evaluation "runs" reads back turned on

  @attach-refused
  Scenario: An evaluation is not attached at a kind its type is not attached at
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And the evaluation "runs" of the type "PipelineRun" is made counting "Failed" with rules at 3 failures in a row
    When the evaluation "runs" is attached to the component "read"
    Then the evaluation route answered 400 with the code "OPS-20021"

  @last-judgment
  Scenario: An evaluation attached and not yet judged has no last judgment
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And the evaluation "runs" of the type "PipelineRun" is made counting "Failed" with rules at 3 failures in a row
    When the evaluation "runs" is attached to the pipeline
    Then the attachment was taken
    And the pipeline answers the evaluation "runs" with no last judgment

  @date-types
  Scenario Outline: A Date or DateWindow evaluation is made and reads back its configuration as it was stated
    When the evaluation "when" of the type "<type>" is made with a rule on "<field>" Equal <value> and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 201
    And the evaluation "when" reads back the configuration member "<member>" as <read>

    Examples:
      | type       | field    | value   | configuration                                                                                                            | member      | read                        |
      | Date       | relation | "After" | {"moment":"2026-12-08T09:00:00Z","timeZone":"Europe/London","granularity":"Day"}                                         | granularity | "Day"                       |
      | Date       | relation | "After" | {"moment":"2026-12-08T09:00:00Z","timeZone":"America/Chicago","granularity":"Hour"}                                      | timeZone    | "America/Chicago"           |
      | DateWindow | inside   | false   | {"windowKind":"Recurring","days":["Monday","Friday"],"fromTime":"22:00:00","toTime":"02:00:00","timeZone":"Europe/London"} | days        | ["Monday","Friday"]         |
      | DateWindow | inside   | false   | {"windowKind":"Recurring","days":["Tuesday"],"fromTime":"22:00:00","toTime":"02:00:00","timeZone":"Europe/London"}         | toTime      | "02:00:00"                  |
      | DateWindow | inside   | false   | {"windowKind":"Fixed","startsAt":"2026-12-08T09:00:00Z","endsAt":"2026-12-08T17:00:00Z","timeZone":"Europe/London"}        | windowKind  | "Fixed"                     |

  @date-types-refused
  Scenario Outline: A Date or DateWindow evaluation the type cannot judge by is refused with its code, and nothing is made
    When the evaluation "when" of the type "<type>" is made with a rule on "<field>" Equal <value> and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 400 with the code "<code>"
    And the evaluation "when" was not made

    Examples:
      | type       | field    | value   | configuration                                                                                                                         | code      |
      | Date       | relation | "After" | {"moment":"2026-12-08T09:00:00Z","timeZone":"Mars/Olympus","granularity":"Day"}                                                       | OPS-20025 |
      | DateWindow | inside   | false   | {"windowKind":"Recurring","days":["Tuesday"],"fromTime":"22:00:00","toTime":"22:00:00","timeZone":"Europe/London"}                    | OPS-20026 |
      | DateWindow | inside   | false   | {"windowKind":"Fixed","startsAt":"2026-12-08T09:00:00Z","endsAt":"2026-12-08T17:00:00Z","days":["Monday"],"timeZone":"Europe/London"} | OPS-20026 |

  @hcl-lcl
  Scenario Outline: An HCL-LCL evaluation is made and reads back its configuration as it was stated
    When the evaluation "bounds" of the type "HclLcl" is made with a rule on "outside" Equal true and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 201
    And the evaluation "bounds" reads back the configuration member "<member>" as <read>

    Examples:
      | configuration                                                                                       | member      | read       |
      | {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":0}                                     | highLimit   | 0          |
      | {"measuredFact":"latency","limitSource":"Computed","sigmaMultiplier":3,"sampleCount":20,"minimumSamples":5} | limitSource | "Computed" |

  @hcl-lcl-refused
  Scenario Outline: An HCL-LCL evaluation the type cannot judge by is refused with its code, and nothing is made
    When the evaluation "bounds" of the type "HclLcl" is made with a rule on "outside" Equal true and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 400 with the code "<code>"
    And the evaluation "bounds" was not made

    Examples:
      | configuration                                                                                        | code      |
      | {"measuredFact":"nothingReportsThis","limitSource":"Stated","highLimit":0}                           | OPS-20022 |
      | {"measuredFact":"rowsOut","limitSource":"Stated"}                                                    | OPS-20027 |
      | {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":3,"sampleCount":20,"minimumSamples":30} | OPS-20027 |

  @execution-monitor
  Scenario Outline: An ExecutionMonitor evaluation is made and reads back its configuration as it was stated
    When the evaluation "in time" of the type "ExecutionMonitor" is made with a rule on "overrun" Equal true and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 201
    And the evaluation "in time" reads back the configuration member "<member>" as <read>

    Examples:
      | configuration                                                                                   | member            | read      |
      | {"expectationSource":"Stated","startWithinSeconds":60,"runWithinSeconds":300}                   | runWithinSeconds  | 300       |
      | {"expectationSource":"History","historyRunCount":20,"sigmaMultiplier":3,"minimumRuns":5}        | expectationSource | "History" |

  @execution-monitor-window
  Scenario: An ExecutionMonitor watching a DateWindow evaluation is made and reads back the window it watches
    Given the evaluation "window" of the type "DateWindow" is made with a rule on "inside" Equal false and the configuration:
      """
      {"windowKind":"Fixed","startsAt":"2026-12-08T09:00:00Z","endsAt":"2026-12-08T17:00:00Z","timeZone":"Europe/London"}
      """
    When the evaluation "in time" watching the window "window" is made with a rule on "missing" Equal true and the configuration:
      """
      {"expectationSource":"Stated","startWithinSeconds":60}
      """
    Then the evaluation route answered 201

  @execution-monitor-refused
  Scenario Outline: An ExecutionMonitor evaluation whose expectation does not fit its source is refused with its code, and nothing is made
    When the evaluation "in time" of the type "ExecutionMonitor" is made with a rule on "overrun" Equal true and the configuration:
      """
      <configuration>
      """
    Then the evaluation route answered 400 with the code "OPS-20028"
    And the evaluation "in time" was not made

    Examples:
      | configuration                                                                            |
      | {"expectationSource":"Stated"}                                                           |
      | {"expectationSource":"History","historyRunCount":5,"sigmaMultiplier":3,"minimumRuns":9}  |
      | {"expectationSource":"Stated","runWithinSeconds":60,"sigmaMultiplier":3}                 |

  @execution-monitor-refused
  Scenario: An ExecutionMonitor watching an evaluation that is not a DateWindow is refused, and nothing is made
    Given the evaluation "bounds" of the type "HclLcl" is made with a rule on "outside" Equal true and the configuration:
      """
      {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":0}
      """
    When the evaluation "in time" watching the window "bounds" is made with a rule on "missing" Equal true and the configuration:
      """
      {"expectationSource":"Stated","startWithinSeconds":60}
      """
    Then the evaluation route answered 400 with the code "OPS-20029"
    And the evaluation "in time" was not made

  @execution-monitor-refused
  Scenario: An ExecutionMonitor watching a window that was never made is refused, and nothing is made
    When the evaluation "in time" watching a window that was never made is made with a rule on "missing" Equal true and the configuration:
      """
      {"expectationSource":"Stated","startWithinSeconds":60}
      """
    Then the evaluation route answered 404 with the code "OPS-31011"
    And the evaluation "in time" was not made

  @hcl-lcl-attach
  Scenario: An HCL-LCL evaluation is not attached at a kind whose subjects do not report its fact
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And the evaluation "bounds" of the type "HclLcl" is made with a rule on "outside" Equal true and the configuration:
      """
      {"measuredFact":"latency","limitSource":"Stated","highLimit":100}
      """
    When the evaluation "bounds" is attached to the component "read"
    Then the evaluation route answered 400 with the code "OPS-20022"
