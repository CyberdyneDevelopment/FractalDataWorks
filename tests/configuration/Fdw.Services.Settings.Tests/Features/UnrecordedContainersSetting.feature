@FDW-7988 @P0 @Configuration
Feature: Whether a pipeline run may use a table that is not recorded
  The setting UnrecordedContainersInRuns says whether a run may use a table that is not a recorded container of its data store: Allowed or Refused.
  The server states it, and a tenant states its own where the server has not locked it. Where nothing states it, the declared value applies (Allowed).
  A setting that cannot be read, or a value that is neither choice, refuses the run: no value is assumed.

  Scenario: A server that states nothing gets the declared value
    Given the platform states nothing about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may use it

  Scenario: A server that states Refused keeps runs to recorded containers
    Given the platform states "Refused" about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may not use it

  Scenario: A tenant states its own value where the platform has not locked it
    Given the platform states "Refused" about unrecorded containers
    And tenant "A" states "Allowed" about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may use it

  Scenario: Another tenant's value does not apply
    Given the platform states "Refused" about unrecorded containers
    And tenant "B" states "Allowed" about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may not use it

  Scenario: A value the platform locked is the value for every tenant
    Given the platform states "Refused" about unrecorded containers and locks it
    And tenant "A" states "Allowed" about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may not use it

  Scenario: An inactive platform row states nothing
    Given the platform's row states "Refused" about unrecorded containers and is inactive
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may use it

  Scenario: A server that states nothing gets the value its host declared at registration
    Given the platform states nothing about unrecorded containers
    And the host declares "Refused" for unrecorded containers at registration
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run may not use it

  Scenario: A value that is neither choice refuses the run
    Given the platform states "Sometimes" about unrecorded containers
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run is refused with "UNRECORDEDUSE-22962"

  Scenario: Platform settings that cannot be read refuse the run
    Given the platform's settings cannot be read
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run is refused with "UNRECORDEDUSE-72961"

  Scenario: Tenant settings that cannot be read refuse the run
    Given the platform states "Refused" about unrecorded containers
    And the tenants' settings cannot be read
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run is refused with "UNRECORDEDUSE-72961"

  Scenario: A setting with a record and no value row refuses the run
    Given the platform holds the record of the setting without its value row
    When a run of tenant "A" asks whether it may use a table that is not recorded
    Then the run is refused with "UNRECORDEDUSE-62964"
