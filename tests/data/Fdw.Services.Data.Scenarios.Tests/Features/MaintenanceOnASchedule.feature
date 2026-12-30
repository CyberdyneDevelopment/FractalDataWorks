@FDW-10373
Feature: A schedule runs a maintenance pipeline on a data store the host declares
  The store is the platform's own configuration database (PlatformConfiguration). It holds rows of every tenant, so only the global tenant may maintain it (FDW-10466).
  The scheduler host fires the schedule, signs in to the ETL host and starts the run there. Nothing in a scenario fires a schedule or starts a run itself.

  Scenario: The global tenant's schedule purges the old rows and updates the statistics
    Given a person of the global tenant who may maintain data stores
    And the maintenance table holds 5 "global old" rows and 2 "global new" rows
    And a maintenance pipeline that purges the old rows and then updates the statistics of the table
    When a schedule of the maintenance pipeline fires
    Then the schedule started a run that ends Completed
    And run history shows the steps "purge" and "statistics" of the run, both Completed
    And the maintenance table comes to hold 0 "global old" rows and 2 "global new" rows

  Scenario: Another tenant's schedule may not maintain the platform's store
    Given a person of another tenant who may maintain data stores
    And the maintenance table holds 5 "tenant old" rows and 2 "tenant new" rows
    And a maintenance pipeline that purges the old rows of the data store a run parameter gives
    When a schedule that gives the pipeline the platform's store fires
    Then the fire ends Failed with a reason that contains "only the global tenant may maintain it"
    And the fire started no run
    And the maintenance table still holds 5 "tenant old" rows and 2 "tenant new" rows
