@FDW-9639 @Etl @P0
Feature: A Host-scoped buffered writer
  A writer registered in the Host scope (BufferScopes.Host) is one for the host: it writes each call in a DI scope of its own, taken from
  IServiceScopeFactory, and the host drains it when it stops, within the stop grace period (FDW-9639). The writer here is the one generated from
  IFlowReporter's [Buffered], over a reporter registered as scoped that keeps the scope each call was written in.

  Scenario: A Host-scoped writer writes each call in a scope of its own, in the order made, and the host's stop drains it
    Given the flow reporter is registered as a Host-scoped writer whose full queue waits
    When the steps "load, check, publish" start through the host's writer
    And the host stops
    Then the starts were written in the order "load, check, publish"
    And each start was written in a scope of its own
    And every scope a start was written in was disposed
    And the host's writer holds nothing unwritten

  Scenario: A Host-scoped writer first resolved under a caller's authentication context does not write under that caller
    Given the flow reporter is registered as a Host-scoped writer whose full queue waits
    When a caller signed in as "someone@example.com" first resolves the host's writer and starts the step "load" through it
    And the host stops
    Then the starts were written in the order "load"
    And the start was written under no caller's authentication context
    And the host's writer holds nothing unwritten
