@FDW-9940
Feature: Cancelling a data test run
  The data test cancel route cancels data test runs and no other run.

  Scenario: A data test caller cancels their run
    Given a signed-in caller with the permissions "datatests:execute"
    When they cancel a running run of the type "Test" by the data test route
    Then the answer is 200 and the run is cancelled

  Scenario: The route answers no other type of run
    Given a signed-in caller with the permissions "datatests:execute, pipelines:execute"
    When they cancel a running run of the type "Pipeline" by the data test route
    Then the answer is 404 and nothing is cancelled

  Scenario: A caller without the permission is refused
    Given a signed-in caller with the permissions "pipelines:execute"
    When they cancel a running run of the type "Test" by the data test route
    Then the answer is 403 and nothing is cancelled
