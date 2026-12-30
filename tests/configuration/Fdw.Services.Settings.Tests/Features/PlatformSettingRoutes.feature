@FDW-8356 @P0 @Configuration
Feature: The platform settings route creates and reaches the server's record of a setting
  A platform administrator states a declared setting through the platform route whether or not the server holds a record of it yet. A record that is
  switched off is refused as switched off: it is never written by the settings routes and never answered as a setting that does not exist. A value
  stored on it through the server settings route is said to be not in force.

  Scenario: A declared setting the server holds no record of is created, active and locked
    Given the server holds no record of any setting
    When a platform administrator sets "UnrecordedContainersInRuns" to "Refused" and locks it
    Then the settings route answers 200
    And the server holds an active, locked record of "UnrecordedContainersInRuns" that states "Refused"
    And the audit records the change with no value before

  Scenario: A setting the platform does not declare is not found
    Given the server holds no record of any setting
    When a platform administrator sets "NoSuchSetting" to "1" and locks it
    Then the settings route answers 404 with the code "SETTINGS-32900"
    And no setting is written
    And the audit records nothing

  Scenario: The platform route refuses a record that is switched off
    Given the server's record of "UnrecordedContainersInRuns" states "Refused" and is switched off
    When a platform administrator sets "UnrecordedContainersInRuns" to "Allowed" and locks it
    Then the settings route answers 409 with the code "SETTINGS-42902"
    And no setting is written
    And the audit records nothing

  Scenario: A tenant's value is refused while the server's record is switched off
    Given the server's record of "UnrecordedContainersInRuns" states "Refused" and is switched off
    When a platform administrator sets a tenant's "UnrecordedContainersInRuns" to "Allowed"
    Then the settings route answers 409 with the code "SETTINGS-42902"
    And no setting is written
    And the audit records nothing

  Scenario: A tenant's lock is not lifted while the server's record is switched off
    Given the server's record of "UnrecordedContainersInRuns" states "Refused" and is switched off
    And the tenant has locked its own "Allowed" for "UnrecordedContainersInRuns"
    When a platform administrator lifts the tenant's lock on "UnrecordedContainersInRuns"
    Then the settings route answers 409 with the code "SETTINGS-42902"
    And no setting is written
    And the audit records nothing

  Scenario: A read of the stored settings that fails stops the platform change
    Given the server's settings cannot be read by the routes
    When a platform administrator sets "UnrecordedContainersInRuns" to "Refused" and locks it
    Then the settings route answers 502 with the code "SETTINGS-72900"
    And no setting is written
    And the audit records nothing

  Scenario: A value stored on a record that is switched off is said to be not in force
    Given the server's record of "UnrecordedContainersInRuns" states "Refused" and is switched off
    When an administrator updates the server setting "UnrecordedContainersInRuns" to "Allowed"
    Then the settings route answers 200
    And the server holds a switched-off record of "UnrecordedContainersInRuns" that states "Allowed"
    And the answer says the value is not in force

  Scenario: An update that makes the record active says nothing about force
    Given the server's record of "UnrecordedContainersInRuns" states "Refused" and is switched off
    When an administrator updates the server setting "UnrecordedContainersInRuns" to "Allowed" and makes it active
    Then the settings route answers 200
    And the server holds an active, unlocked record of "UnrecordedContainersInRuns" that states "Allowed"
    And the answer has no notice

  Scenario: A setting is updated while descriptions cannot be read, and the answer says so
    Given the server's record of "DescriptionLanguage" states "en-US" and is switched off
    And no description can be read
    When an administrator updates the server setting "DescriptionLanguage" to "en-US" and makes it active
    Then the settings route answers 200
    And the server holds an active, unlocked record of "DescriptionLanguage" that states "en-US"
    And the answer says the description could not be read
