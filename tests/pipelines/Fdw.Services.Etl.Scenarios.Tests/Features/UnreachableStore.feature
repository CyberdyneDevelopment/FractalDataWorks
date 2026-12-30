@FDW-8825
Feature: A host says plainly when its own store cannot be reached
  A person asks an ETL host for a pipeline's run history. The history is read from the host's operational store. When the host cannot sign in to that store,
  nothing was wrong with the request, so the host answers as a server fault that names the store's failure, and never as a request to check the input.

  The run states an ETL host in the standby role whose connection to its operational store cannot sign in (FDW_SCENARIO_ETL_HOST_NO_SIGN_IN; the proof rig's WindowsAuth
  against a SQL Server that takes no Kerberos is one; a standby copy does no start work, so it starts, FDW-8827) and a pipeline that host holds (FDW_SCENARIO_PIPELINE). Nothing
  is run and nothing is written.

  @FDW-8826 @unreachable-store
  Scenario: The run history of a pipeline answers a server fault when the host cannot sign in to its store
    Given a person who may read pipelines
    When the person reads the run history of a pipeline on the host that cannot sign in to its store
    Then the store answer status is 502
    And the store answer carries the code "MSSQL-71052"
    And the store answer carries no code "MSSQL-22007"
    And the store answer carries no connection string

  # FDW-8827: a live copy does the work that needs its store before it listens, so with the store unreachable it never listens. The run starts the second host itself
  # (live role, OpsDb unreachable) and states its address; its start log holds the failure messages and none that says it starts without its runs.
  @FDW-8827 @unreachable-store
  Scenario: A live ETL host whose store can be reached starts and answers
    When the person asks the live ETL host for its health
    Then the store answer status is 200

  @FDW-8827 @unreachable-store
  Scenario: A live ETL host started with its store unreachable does not listen
    When the person asks the ETL host that was started with its store unreachable for its health
    Then no host answers because nothing listens at its address
