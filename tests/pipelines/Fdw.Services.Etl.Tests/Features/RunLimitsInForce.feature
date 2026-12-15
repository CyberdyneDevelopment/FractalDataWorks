@FDW-9639 @FDW-3085 @Etl @P0
Feature: The run limits in force reach the runs that wait
  A run reads the server and tenant limits when it is admitted. An ETL host reads them again on each pass of its refresh of the run limits, for the
  tenants whose runs wait or run, through the settings provider, and puts them in force (FDW-9639). A raised limit starts more of the runs that wait on
  that pass, with no restart; a lowered one starts none beyond it and stops no run in flight. The runs here belong to one tenant and to pipelines of
  their own, so only the server and tenant limits hold them back.

  Scenario: Raising the limit while runs wait admits more on the next pass
    Given the settings state a server limit of 1 and a tenant limit of 5
    And 3 runs of the tenant are admitted
    Then 1 run is in flight and 2 wait
    When the settings state a server limit of 3
    And the refresh of the run limits passes
    Then 3 runs are in flight and 0 wait
    And the scheduler said once that the limits changed

  Scenario: Lowering the limit admits none beyond the new limit
    Given the settings state a server limit of 2 and a tenant limit of 5
    And 4 runs of the tenant are admitted
    Then 2 runs are in flight and 2 wait
    When the settings state a server limit of 1
    And the refresh of the run limits passes
    Then 2 runs are in flight and 2 wait
    When a run in flight ends
    Then 1 run is in flight and 2 wait
    When a run in flight ends
    Then 1 run is in flight and 1 wait

  Scenario: Raising a tenant's limit admits more of that tenant's runs on the next pass
    Given the settings state a server limit of 10 and a tenant limit of 1
    And 2 runs of the tenant are admitted
    Then 1 run is in flight and 1 wait
    When the settings state a tenant limit of 2
    And the refresh of the run limits passes
    Then 2 runs are in flight and 0 wait

  Scenario: A pass with no run waiting or in flight reads no setting
    Given the settings state a server limit of 1 and a tenant limit of 1
    When the refresh of the run limits passes
    Then the settings were read 0 times

  Scenario: Limits a pass cannot read leave the limits in force, and say so
    Given the settings state a server limit of 1 and a tenant limit of 5
    And 2 runs of the tenant are admitted
    When the settings state no server limit
    And the refresh of the run limits passes
    Then 1 run is in flight and 1 wait
    And the refresh said once that the limits could not be read
