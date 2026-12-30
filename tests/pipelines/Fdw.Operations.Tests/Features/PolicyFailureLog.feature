@FDW-8848 @FDW-9493 @P1 @Logging
Feature: A policy that cannot act writes its line where it fails
  The line carries the code of the failure, so what the evaluator reports as a policy that failed is also in the journal under its own code.

  Scenario: A StopRun policy handed no run fails, and the failure is logged
    Given a StopRun policy in a host that can stop runs
    When it acts on a firing that carries no run
    Then it fails, and the line "EvaluationRunMissing" is written

  Scenario: A StopRun policy whose service the host did not register fails, and the failure is logged
    Given a StopRun policy in a host that cannot stop runs
    When it acts on a firing that carries a run
    Then it fails, and the line "PolicyServiceMissing" is written
