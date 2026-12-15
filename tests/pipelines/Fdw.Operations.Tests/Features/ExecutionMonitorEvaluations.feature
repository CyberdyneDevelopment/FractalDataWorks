@FDW-9502 @FDW-9643 @P1 @Etl
Feature: ExecutionMonitor evaluations judge whether a pipeline's runs and a schedule's fires happen in time
  The evaluation reads only the executions contract. A run late to start, a run past its expected time, a window with no run and a due fire not
  seen are each a fact; the occurrence it judges goes into the entry key, so a rule fires once for it. Each configuration is read from JSON by
  the type, as the create route reads it, checked by the type's Check, and built into an evaluator by its factory.

  Scenario: The type is an option of EvaluationTypes and judges the pipeline and schedule watches
    Then the evaluation type "ExecutionMonitor" judges exactly "PipelineWatch, ScheduleWatch"
    And the ExecutionMonitor member "ExpectationSource" takes "History, Stated"

  Scenario: A Stated run limit fires overrun on a run that has run past it, and the run is the occurrence
    Given the ExecutionMonitor configuration {"expectationSource":"Stated","runWithinSeconds":300}
    And a run of the pipeline started 600 seconds ago and has not ended
    When the pipeline is measured
    Then the ExecutionMonitor measured "overrun" is true
    And the ExecutionMonitor measured "runTime" is 600 seconds
    And the ExecutionMonitor measured "expectedRunTime" is 300 seconds
    And the occurrence is the run that overran

  Scenario: A run within its Stated limit does not overrun and opens no occurrence
    Given the ExecutionMonitor configuration {"expectationSource":"Stated","runWithinSeconds":300}
    And a run of the pipeline started 120 seconds ago and has not ended
    When the pipeline is measured
    Then the ExecutionMonitor measured "overrun" is false
    And the occurrence is none

  Scenario: A run queued past its start limit is late
    Given the ExecutionMonitor configuration {"expectationSource":"Stated","startWithinSeconds":60}
    And a run of the pipeline was queued 300 seconds ago and has not started
    When the pipeline is measured
    Then the ExecutionMonitor measured "late" is true
    And the ExecutionMonitor measured "startDelay" is 300 seconds
    And the ExecutionMonitor measured "overrun" is not measured

  Scenario: History with fewer ended runs than its minimum is not judged
    Given the ExecutionMonitor configuration {"expectationSource":"History","historyRunCount":5,"sigmaMultiplier":2,"minimumRuns":3}
    And the pipeline's ended runs took "100, 110" seconds
    When the pipeline is measured
    Then the ExecutionMonitor does not judge it, because "HistoryTooShort"

  Scenario: History expects the mean plus the stated deviations of the newest ended runs
    Given the ExecutionMonitor configuration {"expectationSource":"History","historyRunCount":5,"sigmaMultiplier":2,"minimumRuns":3}
    And the pipeline's ended runs took "100, 110, 120" seconds
    And a run of the pipeline started 200 seconds ago and has not ended
    When the pipeline is measured
    Then the ExecutionMonitor measured "expectedRunTime" is 130 seconds
    And the ExecutionMonitor measured "historyRuns" is 3 runs
    And the ExecutionMonitor measured "overrun" is true

  Scenario: A schedule whose due fire was not seen past its start limit is missing, with no run at all
    Given the ExecutionMonitor configuration {"expectationSource":"Stated","startWithinSeconds":60}
    And the schedule was due 600 seconds ago and no fire was seen
    When the schedule is measured
    Then the ExecutionMonitor measured "missing" is true
    And the occurrence is the due time

  Scenario: A schedule's due fire that is still running is not missing
    Given the ExecutionMonitor configuration {"expectationSource":"Stated","startWithinSeconds":60}
    And the schedule was due 600 seconds ago and a fire for that due time started and has not ended
    When the schedule is measured
    Then the ExecutionMonitor measured "missing" is false

  Scenario: A window whose last occurrence ended with no run is missing
    Given a fixed DateWindow evaluation that ended 3600 seconds ago after an hour
    And the ExecutionMonitor configuration watches that window with {"expectationSource":"Stated","startWithinSeconds":60}
    When the pipeline is measured
    Then the ExecutionMonitor measured "missing" is true
    And the occurrence is the window's start

  Scenario Outline: A configuration that does not fit is refused when it is checked
    Given the ExecutionMonitor configuration <configuration>
    When the ExecutionMonitor configuration is read and checked
    Then the ExecutionMonitor configuration is refused with "<code>"

    Examples:
      | configuration                                                                                    | code                           |
      | {"expectationSource":"Guessed","runWithinSeconds":60}                                            | EvaluationConfigurationInvalid |
      | {"expectationSource":"Stated"}                                                                   | ExpectationInvalid             |
      | {"expectationSource":"Stated","runWithinSeconds":0}                                              | ExpectationInvalid             |
      | {"expectationSource":"Stated","runWithinSeconds":60,"historyRunCount":5}                         | ExpectationInvalid             |
      | {"expectationSource":"History","historyRunCount":1,"sigmaMultiplier":2,"minimumRuns":1}          | ExpectationInvalid             |
      | {"expectationSource":"History","historyRunCount":5,"sigmaMultiplier":2,"minimumRuns":6}          | ExpectationInvalid             |
      | {"expectationSource":"History","historyRunCount":5,"sigmaMultiplier":0,"minimumRuns":3}          | ExpectationInvalid             |
      | {"expectationSource":"Stated","startWithinSeconds":0}                                            | ExpectationInvalid             |

  Scenario Outline: A window must be a DateWindow evaluation that exists
    Given the window evaluation is <window>
    And the ExecutionMonitor configuration watches that window with {"expectationSource":"Stated","startWithinSeconds":60}
    When the ExecutionMonitor configuration is read and checked
    Then the ExecutionMonitor configuration is refused with "<code>"

    Examples:
      | window               | code                          |
      | not there            | WindowEvaluationNotFound      |
      | an HCL-LCL evaluation | WindowEvaluationNotDateWindow |

  Scenario Outline: The seconds between two sweep passes are the type's declared default, which a host overrides
    When the ExecutionMonitor type registers with <stated>
    Then its sweeps pass every <seconds> seconds

    Examples:
      | stated                                                      | seconds |
      | nothing stated                                              | 60      |
      | the default overridden to 15                                | 15      |
      | the default overridden to 15 and its configuration stating 30 | 30    |
