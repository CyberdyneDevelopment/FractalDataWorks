@FDW-8432 @P0 @Slots
Feature: A standby copy probes no connection
  An app on A/B slots runs twice. Only the live copy does what nobody asked for (FDW-8432). The health monitor calls every
  configured connection and records how it answered, so on a standby copy it does neither. It asks the copy's role before
  each pass, at start and on every scan, because a swap changes a running copy's role.

  Background:
    Given a connection "Orders" that is checked at start and on every scan, whose probe answers healthy

  Scenario: A live copy probes each connection and records its health
    Given the copy's role says live at start and at the first scan, and standby after them
    When the health monitor has run its start and its first scan
    Then "Orders" was probed 2 times
    And 2 health checks of "Orders" were recorded

  Scenario: A standby copy probes nothing and records nothing
    Given the copy's role says standby
    When the health monitor has run its start and its first scan
    Then no connection was probed
    And no health check was recorded
    And the monitor said for every pass that it skipped it because the copy is standby

  Scenario: A copy whose role cannot be read is treated as standby
    Given the copy's role cannot be read
    When the health monitor has run its start and its first scan
    Then no connection was probed
    And no health check was recorded
    And the monitor said for every pass that it skipped it because the role is unknown

  Scenario: A host with no slot file probes as it did before
    Given the host declares no slot file
    When the health monitor has run its start and its first scan
    Then "Orders" was probed at least 2 times
    And the monitor skipped no pass

  Scenario: The role is asked on every pass, so a swap starts the probes
    Given the copy's role says standby at start, live at the first scan, and standby after them
    When the health monitor has run its start and its first scan
    Then "Orders" was probed 1 time
    And 1 health check of "Orders" was recorded
