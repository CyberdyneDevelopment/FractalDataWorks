@FDW-11056 @P0 @Security @Scheduling
Feature: A changed schedule never uses rights that the person who changed it does not have
  Person A lets the runs of the schedule "Nightly" act as them, or a schedule holds run roles that its creator named. Somebody else who may edit schedules can
  still change when it runs and switch it on or off. What it runs - the pipeline, the parameters and the run roles - they change only with rights they hold:
  otherwise the update is refused and nothing is saved.

  Scenario: Another person cannot point a schedule with a grant at another pipeline
    Given the schedule "Nightly" runs "Orders" as person A
    When person B selects the pipeline "Ledger" holding the run role "etl-runner"
    Then the schedule change is refused because it uses another person's rights
    And nothing of the schedule is saved

  Scenario: Another person cannot change the pipeline of run roles they do not hold
    Given the schedule "Nightly" runs "Orders" with its run roles only
    When person B selects the pipeline "Ledger" holding the run role "etl-runner"
    Then the schedule change is refused because of run roles the person does not hold
    And nothing of the schedule is saved

  Scenario: Another person still changes when the schedule runs and switches it off
    Given the schedule "Nightly" runs "Orders" as person A
    When person B changes its time and switches it off
    Then the schedule change is saved and the runs still act as person A

  Scenario: The person who gave the grant still changes what the schedule runs
    Given the schedule "Nightly" runs "Orders" as person A
    When person A selects the pipeline "Ledger"
    Then the schedule change is saved and the runs still act as person A

  Scenario: A new webhook secret is refused without the webhook's run roles
    When a caller holding the role "etl-runner" asks for a new secret of a webhook that runs as "finance-runner"
    Then no new secret is made

  Scenario: A new webhook secret is made with the webhook's run roles
    When a caller holding the role "finance-runner" asks for a new secret of a webhook that runs as "finance-runner"
    Then a new secret is made
