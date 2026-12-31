@FDW-11088
Feature: A pipeline that is turned off is not run
  Whoever starts it is refused. Before FDW-11088 isEnabled false stopped nothing, also when the failure rule had turned the pipeline off.

  Scenario Outline: A start of a pipeline that is off is refused
    Given a pipeline that <turnedOffBy> turned off
    When <way> starts it
    Then the start is refused because the pipeline is off

    Examples:
      | turnedOffBy      | way                |
      | a person         | a person           |
      | a person         | a webhook          |
      | a person         | a calling pipeline |
      | a person         | a schedule         |
      | the failure rule | a person           |
      | the failure rule | a webhook          |
      | the failure rule | a calling pipeline |
      | the failure rule | a schedule         |

  Scenario: A trial run of a pipeline that is off runs
    Given a pipeline that a person turned off
    When a person starts a trial run of it
    Then the trial run completes

  Scenario: A queued run does not start once its pipeline is turned off
    Given a slow pipeline that queues a second run
    When a second run of the pipeline is started while the first one runs
    And the pipeline is turned off
    Then the waiting run fails with "PIPELINERUNS-20835"
