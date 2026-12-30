@FDW-3865 @FDW-9493 @Etl
Feature: Reporting a run's component figures to the evaluator
  A component's figures come from the link counts, error outputs count as rejected and not as rows out, the run time is reported only when the executor
  says it, a report states the component's subject, and a failing or slow evaluator never fails or holds the run.

  The run "load": extract sent 1000 rows to clean, which passed 940 to write and rejected 60 through its error output to audit.

  @P0
  Scenario: A component's figures are what came in, what left, and what left through an error output
    Then the figures of "clean" are 1000 rows in, 940 out and 60 rejected, with no run time
    And the figures of "clean" in 6 seconds carry the run time of 6 seconds

  @P0
  Scenario: A finished component is reported under its subject, with its figures
    Given the evaluator answers every report
    When "clean" finishes in 6 seconds
    And the progress drains
    Then the one report is of the component "load/clean" with its Id, for the tenant and the run, now
    And that report states 60 rejected and the run time of 6 seconds

  @P0
  Scenario: Every component that finishes is reported in the order it finished
    Given the evaluator answers every report
    And the run has no Id
    When the components "extract, clean, write" finish in turn
    And the progress drains
    Then the components reported are "load/extract, load/clean, load/write"
    And no report carries a run Id

  @P0
  Scenario: The progress the caller set is told too
    Given the evaluator answers every report
    And the caller watches the run's progress
    When "clean" finishes
    And the progress drains
    Then the caller's progress was told of "clean"

  @P0
  Scenario: An evaluator that throws never fails the run, and the next component is still reported
    Given the evaluator throws on its first report
    When the components "clean, write" finish in turn
    And the progress drains
    Then 2 reports were made

  @P0
  Scenario: A report that never answers does not hold the end of the run past the limit
    Given the evaluator never answers, and ignores its token
    And a report limit of 200 milliseconds
    When the components "clean, write" finish in turn
    Then the progress drains within 20 seconds

  @P0
  Scenario: The limit cancels the report in flight through the token it was given
    Given the evaluator never answers, and honours its token
    And a report limit of 200 milliseconds
    When "clean" finishes
    Then the progress drains within 20 seconds
    And the report in flight saw its cancel within 20 seconds

  @P0
  Scenario: Every figure is still judged when the evaluator answers within the limit
    Given the evaluator answers every report
    And a report limit of 200 milliseconds
    When the components "clean, write" finish in turn
    And the progress drains
    Then the components reported are "load/clean, load/write"

  @P0
  Scenario: A limit of zero is refused
    When a progress with a report limit of 0 milliseconds is made
    Then it is refused as out of range

  @P0
  Scenario: A component with no Id in the configuration is not reported, and the others are
    Given the evaluator answers every report
    When the components "unknown, clean" finish in turn
    And the progress drains
    Then the components reported are "load/clean"
