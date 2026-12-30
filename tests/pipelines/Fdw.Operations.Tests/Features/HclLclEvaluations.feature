@FDW-9501 @FDW-9633 @P1 @Etl
Feature: HCL-LCL evaluations judge a number a subject reports against control limits
  The limits are Stated, or Computed from the samples the evaluation keeps of the fact on the subject. Each configuration is read from JSON by
  the type, as the create and update routes read it, checked by the type's Check, and built into an evaluator by its factory. Computed limits
  read the samples before the new one is kept, so a value is never inside its own limits.

  Scenario: The type is an option of EvaluationTypes and judges exactly the subjects that report a number
    Then the evaluation type "HclLcl" is shown as "HCL-LCL"
    And it judges exactly the subjects that report a fact whose kind is a number, among them "ComponentRun" and "ConnectionCheck"
    And its member "LimitSource" takes "Computed, Stated"

  Scenario: Stated limits fire on a component run's rows out above the high limit
    Given the HCL-LCL configuration {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":0}
    When a component run with 5 rows out is measured
    Then the HCL-LCL measured "value" is 5
    And the HCL-LCL measured "aboveHigh" is true
    And the HCL-LCL measured "outside" is true
    And the HCL-LCL measured "belowLow" is false
    And the HCL-LCL measured "samples" is 0
    And the HCL-LCL measured "mean" is none

  Scenario: Computed limits do not judge until enough samples are kept, then judge without the value being judged
    Given the HCL-LCL configuration {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":2,"sampleCount":5,"minimumSamples":3}
    When component runs with rows out "10, 12, 11" are measured
    Then each of them is not judged, because "SamplesTooFew"
    When a component run with 40 rows out is measured
    Then the HCL-LCL measured "mean" is 11
    And the HCL-LCL measured "sigma" is 1
    And the HCL-LCL measured "highLimit" is 13
    And the HCL-LCL measured "lowLimit" is 9
    And the HCL-LCL measured "samples" is 3
    And the HCL-LCL measured "outside" is true

  Scenario: Computed limits read only the newest SampleCount samples
    Given the HCL-LCL configuration {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":2,"sampleCount":2,"minimumSamples":2}
    When component runs with rows out "100, 10, 12" are measured
    And a component run with 11 rows out is measured
    Then the HCL-LCL measured "mean" is 11
    And the HCL-LCL measured "samples" is 2
    And the HCL-LCL measured "outside" is false

  Scenario: Samples past the number the host keeps are removed when a new one is kept
    Given the host keeps 3 samples of a fact on a subject
    And the HCL-LCL configuration {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":1000}
    When component runs with rows out "1, 2, 3, 4, 5" are measured
    Then the samples kept of "rowsOut" on the subject are "5, 4, 3"

  Scenario: An HCL-LCL on a connection's latency judges it in milliseconds
    Given the HCL-LCL configuration {"measuredFact":"latency","limitSource":"Stated","highLimit":100}
    When a connection check with a latency of 250 milliseconds is measured
    Then the HCL-LCL measured "value" is 250
    And the HCL-LCL measured "outside" is true

  Scenario: A connection check that never reached a probe reports no latency and is not judged
    Given the HCL-LCL configuration {"measuredFact":"latency","limitSource":"Stated","highLimit":100}
    When a connection check that never reached a probe is measured
    Then it is not judged, because "FactNotMeasured"

  Scenario Outline: A configuration that does not fit is refused when it is checked
    Given the host keeps 3 samples of a fact on a subject
    And the HCL-LCL configuration <configuration>
    When the HCL-LCL configuration is read and checked
    Then the HCL-LCL configuration is refused with "<code>"

    Examples:
      | configuration                                                                                                   | code                           |
      | {"measuredFact":"nothingReportsThis","limitSource":"Stated","highLimit":1}                                      | EvaluationFactNotReported      |
      | {"measuredFact":"resultCode","limitSource":"Stated","highLimit":1}                                              | EvaluationFactNotReported      |
      | {"measuredFact":"rowsOut","limitSource":"Guessed","highLimit":1}                                                | EvaluationConfigurationInvalid |
      | {"measuredFact":"rowsOut","limitSource":"Stated"}                                                               | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":1,"lowLimit":5}                                    | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Stated","highLimit":5,"sampleCount":3}                                 | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Computed","sampleCount":3,"minimumSamples":2}                          | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":2,"sampleCount":5,"minimumSamples":2}      | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":2,"sampleCount":3,"minimumSamples":4}      | ControlLimitsInvalid           |
      | {"measuredFact":"rowsOut","limitSource":"Computed","sigmaMultiplier":2,"sampleCount":3,"minimumSamples":2,"highLimit":9} | ControlLimitsInvalid |

  Scenario Outline: An evaluation attaches only at a kind whose subjects report its fact
    Given the HCL-LCL configuration {"measuredFact":"<fact>","limitSource":"Stated","highLimit":1}
    Then attaching it at "<kind>" answers "<answer>"

    Examples:
      | fact    | kind       | answer                    |
      | rowsOut | Component  | Success                   |
      | latency | Connection | Success                   |
      | rowsOut | Connection | EvaluationFactNotReported |
      | latency | Component  | EvaluationFactNotReported |

  Scenario Outline: The number of samples kept is the type's declared default, which a host overrides at registration and its configuration overrides again
    When the HCL-LCL type registers with <stated>
    Then it keeps <kept> samples of a fact on a subject

    Examples:
      | stated                                                    | kept |
      | nothing stated                                            | 500  |
      | the default overridden to 7                               | 7    |
      | the default overridden to 7 and its configuration stating 9 | 9  |
