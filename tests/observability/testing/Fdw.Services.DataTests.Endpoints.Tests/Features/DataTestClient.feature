@FDW-9927
Feature: A program uses the data test routes through the client
  DataTestApiClient calls the routes a host serves and answers a failed result where the host refuses.

  Scenario Outline: Each call goes to its route
    When the client is asked to <call>
    Then it sends the verb and path of the <route> route

    Examples:
      | call         | route      |
      | save a suite | save suite |
      | submit a run | submit run |
      | read a run   | read run   |

  Scenario: Cancelling goes to the data test cancel route
    When the client is asked to cancel a run
    Then it posts to the run's cancel path

  Scenario: A read run is answered with its steps
    Given the host answers a run whose second step failed
    When the client is asked to read a run
    Then the client's steps read "Passed, Failed, Skipped"

  Scenario: A refused submit is a failed result
    Given the host refuses the call with status 429
    When the client is asked to submit a run
    Then the client's result is a failure
