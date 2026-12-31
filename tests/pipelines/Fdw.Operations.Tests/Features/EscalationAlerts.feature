@FDW-3863 @FDW-9493 @P0 @Etl
Feature: An evaluation that fires opens one alert on its Alert policy, and the policy walks the alert
  A rule refers to its Alert policy by the policy's Id. An evaluation that fires opens one alert on that policy; a second firing opens nothing while the
  alert is open; a resolved alert cools down; a policy that cannot be used is refused with its own code; a person takes or closes an alert only when its
  state allows; and a level whose priority setting is missing is not sent and not recorded as sent.

  Background:
    Given the Alert policy "Ops" with two levels and a cooldown of 30 minutes

  Scenario: An evaluation that fires opens one alert on its policy
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "Opened"
    And the alert is firing at level 0 on the policy "Ops", fired at the start
    And 1 alert is stored

  Scenario: An evaluation that fires again while its alert is open opens nothing new
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "AlreadyOpen", with the first alert
    And 1 alert is stored

  Scenario: An evaluation resolved within the policy's cooldown opens nothing, and after it opens a new alert
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And "alex" resolves the alert
    And it is 29 minutes after the start
    And the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "CoolingDown"
    When it is 30 minutes after the start
    And the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "Opened"
    And 2 alerts are stored

  Scenario Outline: A policy that cannot be used is refused with its own code and opens nothing
    Given the policy "Ops" <state>
    When the evaluation "FailedRuns" fires on the policy "<fired on>"
    Then the open is refused with the code "<code>"
    And no alert is stored

    Examples:
      | state           | fired on | code                  |
      | is as stated    | Nobody   | ESCALATIONALERT-31005 |
      | is switched off | Ops      | ESCALATIONALERT-21007 |
      | has no level    | Ops      | ESCALATIONALERT-21009 |

  Scenario: A person acknowledges a firing alert once and resolves an open one once
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And "alex" acknowledges the alert
    Then the alert is "Acknowledged" by "alex"
    When "alex" acknowledges the alert
    Then that is refused
    When "alex" resolves the alert
    Then the alert is "Resolved" at the start
    When "alex" resolves the alert
    Then that is refused

  Scenario: A state that is not one of the three is refused
    When the alerts in the state "Pending" are listed
    Then the list is refused

  Scenario: A level is not sent, and not recorded as sent, when the priority setting is missing
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the alerts are advanced to 10 minutes after the start
    Then 0 levels are sent
    And the alert is at level 0

  Scenario: Nothing is sent before the first level's delay has passed
    Given the escalation priority setting is "High"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the alerts are advanced to 4 minutes after the start
    Then 0 levels are sent

  @FDW-10864
  Scenario: A level is sent through the channel of its policy's tenant when another tenant has one of the same name
    Given the escalation priority setting is "High"
    And the policy "Ops" belongs to "our tenant"
    And "our tenant" has the channel of the levels
    And "another tenant" has the channel of the levels
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the alerts are advanced to 10 minutes after the start
    Then 1 level is sent
    And the channel of "our tenant" was sent 1 message
    And the channel of "another tenant" was sent 0 messages

  @FDW-10864
  Scenario: A level whose channel only another tenant has is not sent, and not recorded as sent
    Given the escalation priority setting is "High"
    And the policy "Ops" belongs to "our tenant"
    And "another tenant" has the channel of the levels
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the alerts are advanced to 10 minutes after the start
    Then 0 levels are sent
    And the alert is at level 0
    And the channel of "another tenant" was sent 0 messages

  Scenario: An open alert on a policy that was switched off is not advanced, and the pass reads only the enabled policies
    Given the escalation priority setting is "High"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the policy "Ops" is switched off
    And the alerts are advanced to 10 minutes after the start
    Then 0 levels are sent
    And the alert is at level 0
    And the enabled policies were read 1 time

  @FDW-8238
  Scenario: A policy another host just wrote is found after one look at the published changes
    Given this host's list lacks "Ops" and another host has written it
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "Opened"
    And the published changes were looked at 1 time
    And the list of policies was read 2 times

  @FDW-8238
  Scenario: A policy no host wrote is not found after one look and one more read
    Given no host has written the policy "Ops"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the open is refused with the code "ESCALATIONALERT-31005"
    And the published changes were looked at 1 time
    And the list of policies was read 2 times
    And no alert is stored

  @FDW-8238 @P1
  Scenario: A policy the list holds is found without a look
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "Opened"
    And the published changes were looked at 0 times

  @FDW-8238
  Scenario: A look that cannot read the published changes is passed up, and not answered as not found
    Given this host's list lacks "Ops" and another host has written it
    And the published changes cannot be read: "the change tokens could not be read"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the open is refused with the message "the change tokens could not be read"
    And the list of policies was read 1 time
    And no alert is stored

  @FDW-8238
  Scenario: A failed read after the look is passed up with its own failure
    Given the second read of this host's list fails: "the store is down"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the open is refused with the message "the store is down"
    And no alert is stored

  @Security
  Scenario: An alert of another tenant answers as one that does not exist
    Given an alert of "another tenant" is firing
    When "alex" acknowledges the alert of "another tenant"
    Then that is refused
    When the alerts are listed
    Then no alert is listed

  @Security
  Scenario: A run of the global tenant reaches only its own tenant's alerts
    Given a run of the global tenant is acting
    And an alert of "our tenant" is firing
    And an alert of "the global tenant" is firing
    When the alerts are listed
    Then the alerts listed are those of "the global tenant"
    When "run" acknowledges the alert of "our tenant"
    Then that is refused
    And the alert of "our tenant" is still firing

  @Security
  Scenario: The platform reaches no system tenant alert
    Given the platform is acting
    And an alert of "the system tenant" is firing
    And an alert of "another tenant" is firing
    When the alerts are listed
    Then the alerts listed are those of "another tenant"
    When "platform" acknowledges the alert of "the system tenant"
    Then that is refused
    And the alert of "the system tenant" is still firing

  @Security
  Scenario: A policy of the platform walks a tenant's alert
    Given the escalation priority setting is "High"
    And the policy "Ops" belongs to "the global tenant"
    And "the global tenant" has the channel of the levels
    When the evaluation "FailedRuns" fires on the policy "Ops"
    And the alerts are advanced to 10 minutes after the start
    Then the channel of "the global tenant" was sent 1 message

  @Security
  Scenario: A policy of another tenant opens nothing, and does not fail
    Given the policy "Ops" belongs to "another tenant"
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the answer is "OfAnotherTenant"
    And no alert is stored

  @Security
  Scenario: An alert that is open on a policy of another tenant sends nothing
    Given the escalation priority setting is "High"
    And "another tenant" has the channel of the levels
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Given the policy "Ops" belongs to "another tenant"
    When the alerts are advanced to 10 minutes after the start
    Then 0 levels are sent
    And the channel of "another tenant" was sent 0 messages

  @Security
  Scenario: A policy whose tenant cannot be read opens nothing
    Given the tenant of the policy "Ops" cannot be read
    When the evaluation "FailedRuns" fires on the policy "Ops"
    Then the open is refused with the message "the store refused the query"
    And no alert is stored
