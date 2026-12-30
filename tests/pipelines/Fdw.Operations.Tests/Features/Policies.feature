@FDW-9493 @Policies
Feature: What each policy type does when a rule fires it
  A rule of an evaluation refers to a policy by its Id, and the policy's type says what it does: each type acts through its own service and through no
  other, keeps a hold or a pause when its kind says to, and refuses a configuration its type cannot act on.

  @P0
  Scenario Outline: A policy acts through its own service, and through no other
    Given a "<type>" policy
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking only "<service>"

    Examples:
      | type              | service                 |
      | Alert             | the alerts              |
      | StopRun           | the run stopper         |
      | DisablePipeline   | the pipeline disabler   |
      | DisableConnection | the connection disabler |
      | Notify            | the notifier            |

  @P0
  Scenario: A Continue policy acts and asks nothing
    Given a "Continue" policy
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking nothing

  @P1
  Scenario: A Notify policy sends its notification rules in their order
    Given a "Notify" policy whose rules are stored as:
      | ordinal | rule   |
      | 2       | second |
      | 1       | first  |
    When a rule fires it on a run of the pipeline "Orders"
    Then the notifier is asked for the rules "first" then "second"

  @P0
  Scenario: A HoldNewRuns policy for a duration keeps a hold until the minutes it states have passed
    Given a "HoldNewRuns" policy of the kind "ForDuration"
    And it states 30 minutes
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking only "the holds"
    And the hold runs from the time the rule fired until 30 minutes later

  @P0
  Scenario: A HoldNewRuns policy until released keeps a hold with no end
    Given a "HoldNewRuns" policy of the kind "UntilReleased"
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking only "the holds"
    And the hold runs from the time the rule fired with no end

  @P1
  Scenario: A HoldNewRuns policy while the criteria hold keeps nothing: the gate asks the rule each time
    Given a "HoldNewRuns" policy of the kind "WhileCriteriaHold"
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking nothing

  @P0
  Scenario: A PauseSchedule policy until enabled pauses the schedule and keeps no hold
    Given a "PauseSchedule" policy of the kind "UntilEnabled"
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking only "the schedule pauser"

  @P0
  Scenario: A PauseSchedule policy for a duration keeps a pause until the minutes it states have passed
    Given a "PauseSchedule" policy of the kind "ForDuration"
    And it states 15 minutes
    When a rule fires it on a run of the pipeline "Orders"
    Then it acts, asking only "the holds"
    And the hold runs from the time the rule fired until 15 minutes later

  @P1
  Scenario: A HoldNewRuns policy of a kind that does not exist is refused when it fires
    Given a "HoldNewRuns" policy of the kind "Forever"
    When a rule fires it on a run of the pipeline "Orders"
    Then it is refused with "PolicyConfigurationInvalid", asking nothing

  @P1
  Scenario: A HoldNewRuns policy for a duration that states no minutes is refused when it fires
    Given a "HoldNewRuns" policy of the kind "ForDuration"
    When a rule fires it on a run of the pipeline "Orders"
    Then it is refused with "PolicyConfigurationInvalid", asking nothing

  @P0
  Scenario Outline: A policy on a host without its service is refused, and nothing else is asked
    Given a host without the policies' services
    And a "<type>" policy of the kind "<kind>"
    When a rule fires it on a run of the pipeline "Orders"
    Then it is refused with "PolicyServiceMissing", asking nothing

    Examples:
      | type              | kind          |
      | Alert             | UntilEnabled  |
      | StopRun           | UntilEnabled  |
      | DisablePipeline   | UntilEnabled  |
      | DisableConnection | UntilEnabled  |
      | Notify            | UntilEnabled  |
      | PauseSchedule     | UntilEnabled  |
      | HoldNewRuns       | UntilReleased |

  @P0
  Scenario Outline: A policy's configuration that its type cannot act on is refused when it is written
    Given a "<type>" policy of the kind "<kind>"
    And it states <minutes> minutes
    When its configuration is checked
    Then it is refused, saying "<words>"

    Examples:
      | type          | kind          | minutes | words                 |
      | HoldNewRuns   | UntilReleased | 10      | takes no HoldMinutes  |
      | HoldNewRuns   | ForDuration   | 0       | needs HoldMinutes     |
      | HoldNewRuns   | Forever       | 10      | is none of            |
      | PauseSchedule | UntilEnabled  | 10      | takes no PauseMinutes |
      | PauseSchedule | ForDuration   | 0       | needs PauseMinutes    |
      | PauseSchedule | Forever       | 10      | is none of            |

  @P1
  Scenario: A Notify policy that sends no notification rule is refused when it is written
    Given a "Notify" policy whose rules are stored as:
      | ordinal | rule |
    When its configuration is checked
    Then it is refused, saying "at least one notification rule"

  @P1
  Scenario: A Notify policy whose rules share an ordinal is refused when it is written
    Given a "Notify" policy whose rules are stored as:
      | ordinal | rule   |
      | 1       | first  |
      | 1       | second |
    When its configuration is checked
    Then it is refused, saying "must differ"

  @P1
  Scenario Outline: A policy type acts at its moment, on the subjects it states
    Then a "<type>" policy acts "<moment>", and <can> act on a "<subject>"

    Examples:
      | type              | moment      | can    | subject    |
      | HoldNewRuns       | AtAdmission | can    | Pipeline   |
      | HoldNewRuns       | AtAdmission | can    | Server     |
      | HoldNewRuns       | AtAdmission | cannot | Connection |
      | StopRun           | OnFire      | can    | Component  |
      | StopRun           | OnFire      | cannot | Schedule   |
      | PauseSchedule     | OnFire      | can    | Schedule   |
      | PauseSchedule     | OnFire      | cannot | Pipeline   |
      | DisableConnection | OnFire      | can    | Connection |
