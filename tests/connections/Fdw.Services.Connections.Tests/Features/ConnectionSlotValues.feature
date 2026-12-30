@nonparallelizable
Feature: A connection is built with this copy's slot values
  A connection row may state ${name} where the copies of a host differ (FDW-8433). The connection provider fills the fields
  the row's type declares, on a copy, where the connection is built. The stored row keeps the text it states.

  Scenario: An HTTP connection is built with the address of this copy
    Given the environment states "ports__web" as "5160"
    And a stored Http connection "PipelineEventClient" with the address "http://127.0.0.1:${ports__web}/api/v1/"
    When the connection "PipelineEventClient" is resolved
    Then the Http connection is built with the address "http://127.0.0.1:5160/api/v1/"
    And the stored Http row still states the address "http://127.0.0.1:${ports__web}/api/v1/"

  Scenario: A SQL Server connection is built with the database of this copy
    Given the environment states "databases__devOpsDb" as "devOpsDb_B"
    And a stored SQL Server connection "OpsDb" with the database "${databases__devOpsDb}"
    When the connection "OpsDb" is resolved
    Then the SQL Server connection is built with the database "devOpsDb_B"
    And the stored SQL Server row still states the database "${databases__devOpsDb}"

  Scenario: An HTTP connection whose address states a name nothing states is not built
    Given a stored Http connection "ScheduleClient" with the address "${services__scheduler__address}/api/v1/"
    When the connection "ScheduleClient" is resolved
    Then resolving fails and says "ScheduleClient"
    And resolving fails and says "services__scheduler__address"
    And no connection is built

  Scenario: A SQL Server connection whose database states a name nothing states is not built
    Given a stored SQL Server connection "OpsDb" with the database "${databases__devOpsDb}"
    When the connection "OpsDb" is resolved
    Then resolving fails and says "OpsDb"
    And resolving fails and says "databases__devOpsDb"
    And no connection is built

  Scenario: An HTTP row that states a placeholder is accepted and saved as stated
    Given a stored Http connection "PipelineEventClient" with the address "http://127.0.0.1:${ports__web}/api/v1/"
    Then the Http validator accepts the stored row
    And a save of the stored Http row writes "BaseUrl" as "http://127.0.0.1:${ports__web}/api/v1/"

  Scenario: A SQL Server row that states a placeholder is accepted and saved as stated
    Given a stored SQL Server connection "OpsDb" with the database "${databases__devOpsDb}"
    Then the SQL Server validator accepts the stored row
    And a save of the stored SQL Server row writes "Database" as "${databases__devOpsDb}"
