@FDW-9639 @Notifications @P1
Feature: What the end of an execution tells the notification rules
  When an execution item ends, the tracker tells the notification rules, for the root of a tree only (ExecutionTrackingService, EmitTerminalNotifications).
  A rule must be enabled, cover the execution and state a severity that is known; a send that fails, or notification services that are not wired, never
  fail the end. "The workflow" is a running root Workflow item the system completes.

  Scenario: A root item completed under an enabled catch-all rule of the default severity is sent once, on its channel
    Given the running workflow
    And the enabled catch-all rule "CatchAll" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And the channel "console-channel" was asked for once
    And one notification was sent on the channel type "Console"

  Scenario: The completion of a child item sends nothing
    Given the running workflow, a child of another item
    And the enabled catch-all rule "CatchAll" sends on "console-channel" at the severity "Info"
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: A disabled rule sends nothing
    Given the running workflow
    And the disabled rule "DisabledRule" sends on "console-channel" at the severity "Normal"
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: A rule scoped to another workflow sends nothing
    Given the running workflow
    And the enabled rule "ScopedRule" for another workflow sends on "console-channel" at the severity "Normal"
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: With no notification services wired, the completion succeeds and reads no rule
    Given the running workflow
    And no notification services are wired
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And the notification rules were never read
    And no notification was sent

  Scenario: A rule of a severity that is not known sends nothing
    Given the running workflow
    And the enabled catch-all rule "BogusRule" sends on "console-channel" at the severity "Bogus"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: A send that fails does not fail the completion
    Given the running workflow
    And the enabled catch-all rule "CatchAll" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" fails to send: "Send failed"
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
