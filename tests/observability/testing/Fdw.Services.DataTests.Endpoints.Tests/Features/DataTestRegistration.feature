@FDW-9927
Feature: A host that registers data tests can run them
  The registration gives a host the run service, the service that carries submitted runs past their request, and the setting of how many
  run at once.

  Scenario: A registered host resolves the run service
    Given a host that registers data tests
    Then a request's scope resolves the run service
    And the host runs the service that carries submitted runs

  Scenario Outline: A runs-at-once setting that is not a count stops the registration
    Given the setting of data test runs at once is "<stated>"
    When the host registers data tests
    Then the registration is refused

    Examples:
      | stated |
      | 0      |
      | -1     |
      | many   |
