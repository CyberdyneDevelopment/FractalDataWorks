@FDW-10331 @P0
Feature: The live copy starts the stored runs nobody has started

  Scenario Outline: A run that waits to start is started
    Given a stored "<mode>" run in the state "Scheduled"
    When the live copy looks for stored runs
    Then the run is <started>

    Examples:
      | mode   | started                   |
      | Queued | put on the queue          |
      | AtOnce | given to the run starter  |

  Scenario Outline: A copy that is not live starts nothing
    Given a stored "Queued" run in the state "Scheduled"
    And the starting copy's role <role>
    When the copy looks for stored runs
    Then no stored run is started

    Examples:
      | role          |
      | is standby    |
      | is unreadable |

  Scenario: A run this host is starting is left alone
    Given a stored "Queued" run in the state "Scheduled"
    And this host has the run in hand
    When the live copy looks for stored runs
    Then no stored run is started

  @FDW-10386
  Scenario Outline: A run whose parent run is open ends with that parent
    Given a stored "Queued" run in the state "Scheduled"
    And its parent is a "<type>" in the state "<state>"
    When the live copy looks for stored runs
    Then <answer>

    Examples:
      | type         | state     | answer                       |
      | Job          | Running   | no stored run is started     |
      | Job          | Completed | the run is put on the queue  |
      | ScheduleFire | Running   | the run is put on the queue  |

  @FDW-10386
  Scenario: A run whose parent this host is running is started
    Given a stored "Queued" run in the state "Scheduled"
    And its parent is a "Job" in the state "Running"
    And this host has the parent in hand
    When the live copy looks for stored runs
    Then the run is put on the queue

  Scenario: A run that is running is left alone
    Given a stored "Queued" run in the state "Running"
    When the live copy looks for stored runs
    Then no stored run is started

  Scenario: A run that waits for approval is held again
    Given a stored "Queued" run in the state "AwaitingApproval"
    When the live copy looks for stored runs
    Then no stored run is started
    And the run is held for approval

  Scenario: An at-once run that is refused is taken back
    Given a stored "AtOnce" run in the state "Scheduled"
    And the run starter refuses the run
    When the live copy looks for stored runs
    Then the run is taken back

  @FDW-10783
  Scenario: A run refused for its grant keeps the refusal as its reason, not only the cause
    Given a stored "AtOnce" run in the state "Scheduled"
    And the run starter refuses the run because its grant cannot be read: "the store is down"
    When the live copy looks for stored runs
    Then the run is taken back with the text and the code of the grant's refusal, without "the store is down"

  Scenario: A run of the other slot is left when no takeover time is set
    Given a stored "Queued" run in the state "Scheduled"
    And the run was accepted on the other slot
    When the live copy looks for stored runs
    Then no stored run is started

  Scenario Outline: An at-once run in no hand here is ended only when its claim has lapsed
    Given a stored "AtOnce" run in the state "Running"
    And the run started <age> seconds ago
    And the claim of the run "<claim>"
    When the live copy looks for stored runs
    Then the run is <answer>

    Examples:
      | age | claim          | answer             |
      | 300 | is held        | left as it is      |
      | 300 | is gone        | ended as half-done |
      | 300 | cannot be read | left as it is      |
      | 5   | is gone        | left as it is      |
