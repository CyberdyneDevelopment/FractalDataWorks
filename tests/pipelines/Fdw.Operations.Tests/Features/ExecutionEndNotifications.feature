@FDW-9639 @Notifications @P1
Feature: What the end of an execution tells the notification rules
  When an execution item ends, the tracker tells the notification rules, for the root of a tree only (ExecutionTrackingService, EmitTerminalNotifications).
  A rule must belong to the execution's tenant or to the platform, be enabled, cover the execution and state a severity that is known; a send that fails,
  or notification services that are not wired, never fail the end. "The workflow" is a running root Workflow item the system completes.

  Scenario: A root item completed under an enabled catch-all rule of the default severity is sent once, on its channel
    Given the running workflow
    And the enabled catch-all rule "CatchAll" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And the channel "console-channel" was asked for once
    And one notification was sent on the channel type "Console"

  @FDW-10852
  Scenario: The rules of the execution's tenant and of the platform are sent its end, and those of another tenant are not
    Given the running workflow
    And the enabled catch-all rule "Own" sends on "own-channel" at the severity "Info"
    And the enabled catch-all rule "Global" of "the global tenant" sends on "global-channel" at the severity "Info"
    And the enabled catch-all rule "Default" of "the default tenant" sends on "default-channel" at the severity "Info"
    And the enabled catch-all rule "Other" of "another tenant" sends on "other-channel" at the severity "Info"
    And the enabled rule "OtherScoped" of another tenant for this workflow sends on "other-scoped-channel" at the severity "Info"
    And the channel "own-channel" sends what it is given
    And the channel "global-channel" sends what it is given
    And the channel "default-channel" sends what it is given
    And the channel "other-channel" sends what it is given
    And the channel "other-scoped-channel" sends what it is given
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And the channel "own-channel" was asked for once
    And the channel "global-channel" was asked for once
    And the channel "default-channel" was asked for once
    And the channel "other-channel" was never asked for
    And the channel "other-scoped-channel" was never asked for

  @FDW-10852
  Scenario: The end of an execution without a tenant is sent to the rules of the platform only
    Given the running workflow, which states no tenant
    And the enabled catch-all rule "Own" sends on "own-channel" at the severity "Info"
    And the enabled catch-all rule "Global" of "the global tenant" sends on "global-channel" at the severity "Info"
    And the channel "own-channel" sends what it is given
    And the channel "global-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And the channel "global-channel" was asked for once
    And the channel "own-channel" was never asked for

  @FDW-10864
  Scenario: Each rule is sent through a channel of its own tenant, and a platform rule through one of the platform
    Given the running workflow
    And the enabled catch-all rule "Own" sends on "own-channel" at the severity "Info"
    And the enabled catch-all rule "Global" of "the global tenant" sends on "global-channel" at the severity "Info"
    And the channel "own-channel" sends what it is given
    And the channel "global-channel" sends what it is given
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And the channel "own-channel" was asked for in "the execution's tenant"
    And the channel "global-channel" was asked for in "the global tenant"

  Scenario: The completion of a child item sends nothing
    Given the running workflow, a child of another item
    And the enabled catch-all rule "CatchAll" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: A disabled rule sends nothing
    Given the running workflow
    And the disabled rule "DisabledRule" sends on "console-channel" at the severity "Normal"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent

  Scenario: A rule scoped to another workflow sends nothing
    Given the running workflow
    And the enabled rule "ScopedRule" for another workflow sends on "console-channel" at the severity "Normal"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent

  @FDW-10865
  Scenario Outline: A rule limited to a pipeline or a schedule is sent the end of its runs, and of no other
    Given the running run of the pipeline, started <by>
    And the enabled rule "Limited" for "<subject>" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And <sent>

    Examples:
      | by                             | subject          | sent                                                     |
      | by hand                        | the pipeline     | one notification was sent on the channel type "Console" |
      | by a fire of the schedule      | the pipeline     | one notification was sent on the channel type "Console" |
      | by hand                        | another pipeline | no notification was sent                                 |
      | by a fire of the schedule      | the schedule     | one notification was sent on the channel type "Console" |
      | by a fire of the schedule      | another schedule | no notification was sent                                 |
      | by hand                        | the schedule     | no notification was sent                                 |
      | by a fire that cannot be read  | the schedule     | no notification was sent                                 |

  @FDW-10865
  Scenario: A fire that cannot be read keeps no other rule from being sent the end of the run
    Given the running run of the pipeline, started by a fire that cannot be read
    And the enabled rule "OfTheSchedule" for "the schedule" sends on "schedule-channel" at the severity "Info"
    And the enabled rule "OfThePipeline" for "the pipeline" sends on "console-channel" at the severity "Info"
    And the channel "console-channel" sends what it is given
    When the system completes the workflow as failed
    Then the workflow's completion succeeds
    And the channel "console-channel" was asked for once
    And the channel "schedule-channel" was never asked for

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

  Scenario: A rule with no recipient on a channel that needs one is passed over
    Given the running workflow
    And the enabled catch-all rule "MailOfAStep" sends on "mailbox" at the severity "Info"
    And the channel "mailbox" needs a recipient
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent
    And nothing above Information was logged

  Scenario: A rule on a channel that sends only payloads is passed over
    Given the running workflow
    And the enabled catch-all rule "ReplyOfAStep" sends on "replies" at the severity "Info"
    And the channel "replies" sends only payloads
    When the system completes the workflow as succeeded
    Then the workflow's completion succeeds
    And no notification was sent
    And nothing above Information was logged
