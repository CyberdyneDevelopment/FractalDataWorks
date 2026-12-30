@FDW-4350 @FDW-9639 @Execution
Feature: The latest run of each of a set of pipelines
  The latest run of each of a set of pipelines is read in a fixed number of requests per piece of names, inside the caller's tenants (FDW-4350): the
  newest run time of each name asked, the run rows at those times, and the execution items of those runs. "Older" and "newer" are two times an hour
  apart. Unless a scenario says otherwise, the caller acts in tenant A and the tracker reads names in pieces of 500.

  Scenario: Each pipeline answers its newest run
    Given the pipeline runs
      | pipeline | written | run      | state     |
      | Nightly  | older   | old-fail | Failed    |
      | Nightly  | newer   | new-done | Completed |
      | Hourly   | older   | only     | Failed    |
    When the latest runs of "Nightly, Hourly" are read
    Then the latest runs read succeeds
    And the latest run of "Nightly" is "new-done", "Completed"
    And the latest run of "Hourly" is "only", "Failed"

  @OPERATIONS-61153
  Scenario: The run row read names the Metadata CreateDate it matches on
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | newer   | last | Completed |
    When the latest runs of "Nightly" are read
    Then the latest runs read succeeds
    And the latest run of "Nightly" is "last", "Completed"
    And the run row read names the columns "Id, PipelineName, CreateDate"

  Scenario: A pipeline with no run is absent, and that is not a failure
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    When the latest runs of "Nightly, NeverRun" are read
    Then the latest runs read succeeds
    And the latest runs answer "Nightly"
    And the latest runs do not answer "NeverRun"

  Scenario: Three names and thirty names are each read in three requests
    Given 30 pipelines "P0" to "P29" each have one run
    When the latest runs of "P0, P1, P2" are read
    Then the latest runs read made 3 requests
    When the latest runs of the 30 pipelines are read
    Then the latest runs read made 3 requests
    And the latest runs answer 30 pipelines

  Scenario: Names past the piece size are read in further pieces of three requests
    Given the tracker reads names in pieces of 10
    And 25 pipelines "P0" to "P24" each have one run
    When the latest runs of the 25 pipelines are read
    Then the latest runs answer 25 pipelines
    And the latest runs read made 9 requests

  Scenario: Every read of a caller acting in a tenant carries its tenant
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    When the latest runs of "Nightly" are read
    Then the latest runs read made 3 requests
    And every request of the latest runs read keeps to tenant A

  Scenario: A caller acting in the global tenant leaves out only the system tenant
    Given the latest runs are read by a caller acting in the global tenant
    And the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    When the latest runs of "Nightly" are read
    Then every run row request of the latest runs read leaves out only the system tenant

  @FDW-7989 @P0 @Security
  Scenario: Every read of a run of the global tenant leaves out only the system tenant
    Given the latest runs are read by a run of the global tenant
    And the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    When the latest runs of "Nightly" are read
    Then the latest runs read made 3 requests
    And every request of the latest runs read leaves out only the system tenant

  Scenario: Two runs written at the same instant answer the greater Id
    Given the pipeline runs
      | pipeline | written | run                                  | state     |
      | Nightly  | newer   | 00000000-0000-0000-0000-000000000002 | Completed |
      | Nightly  | newer   | 00000000-0000-0000-0000-000000000001 | Failed    |
    When the latest runs of "Nightly" are read
    Then the latest run of "Nightly" is "00000000-0000-0000-0000-000000000002", "Completed"

  Scenario: A run whose item the caller cannot read leaves its pipeline without a run
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    And the caller cannot read the runs' execution items
    When the latest runs of "Nightly" are read
    Then the latest runs read succeeds
    And the latest runs do not answer "Nightly"

  Scenario: Names are matched without regard to case
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    When the latest runs of "Nightly, NIGHTLY" are read
    Then the latest runs answer 1 pipeline
    And the latest run of "nightly" is "last", "Completed"

  Scenario: A newest time that is not a DateTimeOffset is refused naming its type, not read as no time
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    And the store answers the newest time "NewestAt" as a DateTime
    When the latest runs of "Nightly" are read
    Then the latest runs read is refused, naming "DateTime" and "Nightly"

  Scenario: A run row whose CreateDate is not a DateTimeOffset is refused naming its type
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    And the store answers the run row's "CreateDate" as text
    When the latest runs of "Nightly" are read
    Then the latest runs read is refused, naming "String"

  Scenario: A run row whose Id is not a Guid is refused naming its type
    Given the pipeline runs
      | pipeline | written | run  | state     |
      | Nightly  | older   | last | Completed |
    And the store answers the run row's "Id" as text
    When the latest runs of "Nightly" are read
    Then the latest runs read is refused, naming "String" and "Guid"

  Scenario: A tracker built without a piece size refuses and reads nothing
    Given the tracker states no piece size for the latest runs
    When the latest runs of "Nightly" are read
    Then the latest runs read is refused
    And the latest runs read made 0 requests

  Scenario: A blank name is refused and nothing is read
    When the latest runs of "Nightly,  " are read
    Then the latest runs read is refused
    And the latest runs read made 0 requests

  Scenario: The declared piece size is at least 1
    Then the Operations option's latest runs piece size is at least 1

  Scenario: No names read nothing
    When the latest runs of no pipelines are read
    Then the latest runs read succeeds
    And the latest runs answer 0 pipelines
    And the latest runs read made 0 requests
