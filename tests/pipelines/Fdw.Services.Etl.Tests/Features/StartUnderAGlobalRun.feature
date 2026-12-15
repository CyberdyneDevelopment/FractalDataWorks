@FDW-7989 @FDW-1381 @P0 @Etl @nonparallelizable
Feature: A run in the global tenant starts another pipeline
  A run started by an event in the global tenant acts as a run of that tenant. Its Execute pipeline step reads the run's own job item, judges
  the chain of runs above it and records the child under it, in the same tenant. A job item recorded with the empty tenant, as one could be
  before 1.7.0, is read but takes no child: the start says why, and no tenant is guessed for it (FDW-7989).

  Scenario: The Execute pipeline step of a run in the global tenant starts the child under the run's job item
    Given a run started by an event in the global tenant, its job item recorded in the global tenant
    When its Execute pipeline step starts the pipeline "Consolidate"
    Then the start succeeds
    And the child run is recorded in the global tenant under the run's job item

  Scenario: A run whose job item was recorded with the empty tenant starts no child and says why
    Given a run started by an event in the global tenant, its job item recorded with the empty tenant
    When its Execute pipeline step starts the pipeline "Consolidate"
    Then the start is refused, saying the run's job item was recorded without a tenant
    And no child run is recorded

  Scenario: A run request with the empty tenant is refused with a code before it acts as anyone
    Given a run request of the pipeline "Consolidate" whose tenant is empty and which states no person
    When the run's identity is resolved
    Then the run is refused with the code "ETL-21004"
