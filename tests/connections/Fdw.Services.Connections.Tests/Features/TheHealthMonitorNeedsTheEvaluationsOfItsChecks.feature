@FDW-9498 @FDW-9929 @P0 @Configuration @xunit:collection(ConnectionTypesStaticStateCollection)
Feature: The connection health monitor needs the evaluations it judges each check with
  The health monitor judges each check of a connection with the evaluations attached to the connection. A host that runs the monitor without
  the Evaluations service type is refused when it initializes, with the connection domain's own code; it is never left to skip the judging on
  every pass. A host that uses connections and does not run the monitor needs no evaluations.

  Scenario: A host that runs the monitor with no evaluations of connection checks is refused at Initialize
    Given a host that registers the connection domain, the cross-tenant change policy and the descriptions services
    When the connection domain initializes
    Then the host is refused with the code "CONNECTIONS-60392", which says "IEvaluations<ConnectionCheck>"

  Scenario: A host that runs the monitor with the evaluations of connection checks initializes
    Given a host that registers the connection domain, the cross-tenant change policy and the descriptions services
    And the host registers the evaluations of connection checks
    When the connection domain initializes
    Then the host initializes

  Scenario: A host that does not run the monitor initializes with no evaluations of connection checks
    Given a host that registers the connection domain, the cross-tenant change policy and the descriptions services
    And the host does not run the health monitor
    When the connection domain initializes
    Then the host initializes
