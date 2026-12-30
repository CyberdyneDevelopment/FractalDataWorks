@FDW-9498 @P0 @Evaluations
Feature: The health monitor reports each check of a connection to the evaluations attached to it
  After each check of a connection the health monitor records it, then judges it as a ConnectionCheck: whether the probe connected, and how long
  it took. The subject belongs to the connection's own tenant. A check that never reached a probe has no latency, never a latency of zero. Only the
  live copy of an A/B app checks connections, so only it judges them. In each scenario the connections are checked at start only.

  Scenario: A healthy check is judged with its latency under the connection's tenant
    Given the connection "Orders" of the tenant "Afc", whose probe connects
    When the health monitor has run its start and its first scan as the live copy
    Then the check of "Orders" was judged once, as succeeded, with a latency, under the tenant "Afc"
    And the health store kept 1 check of "Orders"

  Scenario: A probe that does not connect is judged as not succeeded, with its latency
    Given the connection "Orders" of the tenant "Afc", whose probe is refused
    When the health monitor has run its start and its first scan as the live copy
    Then the check of "Orders" was judged once, as not succeeded, with a latency, under the tenant "Afc"

  Scenario: A connection that cannot be built is judged as not succeeded, with no latency
    Given the connection "Orders" of the tenant "Afc", which cannot be built
    When the health monitor has run its start and its first scan as the live copy
    Then the check of "Orders" was judged once, as not succeeded, with no latency, under the tenant "Afc"

  Scenario: A check whose connection's tenant cannot be read is recorded and not judged
    Given the connection "Orders" of the tenant "Afc", whose probe connects
    And the tenant of "Orders" cannot be read
    When the health monitor has run its start and its first scan as the live copy
    Then no check was judged
    And the health store kept 1 check of "Orders"
    And the monitor said 1 time that a connection's tenant could not be read

  Scenario: A judging that fails does not stop the check of the next connection
    Given the connection "Orders" of the tenant "Afc", whose probe connects
    And the connection "Players" of the tenant "Nfc", whose probe connects
    And the evaluations refuse to judge "Orders"
    When the health monitor has run its start and its first scan as the live copy
    Then the check of "Players" was judged once, as succeeded, with a latency, under the tenant "Nfc"
    And the health store kept 1 check of "Players"
    And the monitor said 1 time that a check was not judged

  Scenario: A standby copy judges nothing
    Given the connection "Orders" of the tenant "Afc", whose probe connects
    When the health monitor has run its start and its first scan as a standby copy
    Then no check was judged
