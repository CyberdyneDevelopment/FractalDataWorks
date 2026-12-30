@FDW-3216 @Etl @nonparallelizable
Feature: The request of a run that has not started is kept, and read back after a restart
  The request of a pipeline run that has not started is kept in etl.PipelineRunRequest, and the runs are read back after a restart (FDW-3216):
  what is written, a run accepted a second time, the hold, what is removed, and how a restart sorts the stored requests by what their run is now.
  Two ETL hosts share one operational store, and a host takes up only the runs whose request states it (FDW-4084).

  Background:
    Given the run request store's host "reference-etl" keeps its runs in the operational store "Ops"

  @P0 @Etl
  Scenario: The request is inserted as a row of the operational store, and reads back as the same request
    Given the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "monthly-sales" is recorded
    Then the run request store's answer for "monthly-sales" is a success
    And the run request store made one call, an insert into "Ops" "etl" "PipelineRunRequest"
    And the row inserted is of the run "monthly-sales" in its tenant, held until no time, its request reading back as "monthly-sales" with "Size" 5

  @P0 @Etl
  Scenario: A run started due later is inserted with the time it is held until, so a restart holds it again
    Given the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "month-end", held until "2099-01-01T06:00:00Z", is recorded
    Then the run request store's answer for "month-end" is a success
    And the row inserted is of the run "month-end", held until "2099-01-01T06:00:00Z"

  @P0 @Etl
  Scenario: A run accepted a second time has its request rewritten in its row
    Given the run request store's writes answer in turn
      | rows | failure       |
      |      | duplicate key |
      | 1    |               |
    When the run "monthly-sales" is recorded
    Then the run request store's answer for "monthly-sales" is a success
    And the second call rewrites a request holding "monthly-sales" in the row of the run "monthly-sales" only

  @P0 @DataIntegrity
  Scenario: A request that cannot be written is a failure stating the run and the reason
    Given the run request store's writes answer in turn
      | rows | failure           |
      |      | the store is down |
      | 0    |                   |
    When the run "monthly-sales" is recorded
    Then the run request store's answer for "monthly-sales" is a failure stating the run and "the store is down"

  @P0 @DataIntegrity
  Scenario: A run with no tenant, a value that cannot be kept and a host with no store are each refused before anything is written
    Given every write of the run request store succeeds
    When a run of no tenant is recorded
    And the run "odd", whose parameter "Size" holds a value that cannot be kept, is recorded
    And the run request store's host states no operational store
    And the run "unnamed" is recorded
    Then the run request store's answer for "a run of no tenant" is a failure
    And the run request store's answer for "odd" is a failure stating "Size"
    And the run request store's answer for "unnamed" is a failure
    And the run request store made no call

  @P0 @Etl
  Scenario: The hold is written to the row of the run, and a hold with no row is a failure
    Given the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
      | 0    |         |
    When the run "monthly-sales" is held until "2026-10-30T02:00:00Z"
    And the run "missing" is held until "2026-10-30T02:00:00Z"
    Then the run request store's answer for "monthly-sales" is a success
    And the first call writes the hold "2026-10-30T02:00:00Z" to the row of the run "monthly-sales" only
    And the run request store's answer for "missing" is a failure

  @P0 @Etl
  Scenario: Forgetting a run deletes its row
    Given the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "monthly-sales" is forgotten
    Then the run request store's answer for "monthly-sales" is a success
    And the run request store made one call, a delete from "Ops" "etl" "PipelineRunRequest" of the row of the run "monthly-sales" only

  @P0 @Etl
  Scenario: After a restart the waiting runs come back oldest first, a held run with its time, and a run waiting for approval as an approval
    Given the stored rows of this host are of the runs
      | run          | held until           | restarts |
      | waiting-one  |                      | 0        |
      | approval-one |                      | 0        |
      | held-one     | 2026-10-30T02:00:00Z | 0        |
    And the record of the run "held-one" is "Scheduled", made 30 minutes ago
    And the record of the run "waiting-one" is "Scheduled", made 5 minutes ago
    And the record of the run "approval-one" is "AwaitingApproval", made 10 minutes ago
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are "held-one, waiting-one"
    And the recovered run "held-one" is held until "2026-10-30T02:00:00Z"
    And the recovered run "waiting-one" is held until no time
    And the recovered approvals are "approval-one"
    And the recovery counts 0 unstarted records without a request
    And the run request store deleted nothing

  @P0 @DataIntegrity
  Scenario: A stored request whose run has moved on is removed and never started
    Given the stored rows of this host are of the runs
      | run          | held until | restarts |
      | finished-one |            | 0        |
    And the record of the run "finished-one" is "Completed", made 60 minutes ago
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the recovered approvals are ""
    And the run request store deleted the row of the run "finished-one" only

  @P0 @DataIntegrity
  Scenario: A stored request that cannot be read closes its run as failed and is removed
    Given the stored row of the run "unreadable" holds the request text "not json"
    And the record of the run "unreadable" is "Scheduled", made 5 minutes ago
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    And the tracker completes the run "unreadable" as failed with the code "RunRequestUnreadable"
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the run "unreadable" was completed once as failed with the code "RunRequestUnreadable"
    And the run request store deleted one row

  @P0 @DataIntegrity
  Scenario: A run whose record cannot be read keeps its stored request and is not taken up
    Given the stored rows of this host are of the runs
      | run           | held until | restarts |
      | monthly-sales |            | 0        |
    And the record of the run "monthly-sales" cannot be read: "the store is down"
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the run request store deleted nothing

  @P0 @Etl
  Scenario: Unstarted records with no stored request are counted and left as they are
    Given the stored rows of this host are of the runs
      | run      | held until | restarts |
      | with-row |            | 0        |
    And the record of the run "with-row" is "Scheduled", made 5 minutes ago
    And the unstarted records listed are of the runs "with-row, left-one, left-two"
    And no run is listed as waiting for approval
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are "with-row"
    And the recovery counts 2 unstarted records without a request

  @P0 @DataIntegrity
  Scenario: Stored requests that cannot be read are a failure, never an empty recovery
    Given the keys of the stored requests read as none
    And the stored requests cannot be read: "the store is down"
    When the run request store recovers
    Then the recovery fails

  @P0 @DataIntegrity
  Scenario: The keys of the stored requests that cannot be read are a failure, never an empty recovery
    Given the keys of the stored requests cannot be read: "the store is down"
    When the run request store recovers
    Then the recovery fails

  @FDW-4084 @P0 @DataIntegrity
  Scenario: A request is stamped with the id of the Host row of the host that accepted the run
    Given the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "monthly-sales" is recorded
    Then the run request store's answer for "monthly-sales" is a success
    And the one request row inserted states this host
    And the Host row of this host was read once

  @P0 @Security
  Scenario: A request states the person its run acts as
    Given the run "running-one" acts for the person "66666666-0000-0000-0000-000000000006" and continues the run "aaaaaaaa-0000-0000-0000-000000000001"
    And the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "running-one" is recorded
    Then the run request store's answer for "running-one" is a success
    And the one request row inserted states the person "66666666-0000-0000-0000-000000000006"

  @FDW-4084 @P0 @DataIntegrity
  Scenario: The new run of a run started again is stamped with the same host
    Given the tracker answers every run as an open run
    And every write of the run request store succeeds
    When the run "running-one" is started again after 0 restarts
    Then the start-again succeeds
    And the one request row inserted states this host

  @FDW-4084 @P0 @DataIntegrity
  Scenario: A host whose Host row cannot be used accepts no run, starts no run again and recovers nothing
    Given the Host row of this host cannot be read: "no such host"
    And the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    And the stored rows of this host are of the runs
      | run | held until | restarts |
    And no unstarted record is without a stored request
    And the tracker answers every run as an open run
    When the run "monthly-sales" is recorded
    And the run "running-one" is started again after 0 restarts
    And the run request store recovers
    Then the run request store's answer for "monthly-sales" is a failure
    And the start-again fails
    And the recovery fails
    And the run request store made no call

  @FDW-4084 @P0 @DataIntegrity
  Scenario: A Host row with no id is not an identity for the host
    Given the Host row of this host has the id "00000000-0000-0000-0000-000000000000"
    And the run request store's writes answer in turn
      | rows | failure |
      | 1    |         |
    When the run "monthly-sales" is recorded
    Then the run request store's answer for "monthly-sales" is a failure
    And the run request store made no call

  @FDW-4084 @P0 @DataIntegrity
  Scenario: Recovery reads only the requests that state this host
    Given the stored rows of this host are of the runs
      | run | held until | restarts |
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the one read of stored requests filters on "HostId" equal to this host only

  @FDW-4084 @P0 @DataIntegrity
  Scenario: A queued run another host holds is not counted as a run with no request
    Given the stored rows of this host are of the runs
      | run  | held until | restarts |
      | mine |            | 0        |
    And another host holds the run "theirs"
    And the record of the run "mine" is "Scheduled", made 5 minutes ago
    And the unstarted records listed are of the runs "mine, theirs"
    And no run is listed as waiting for approval
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are "mine"
    And the recovery counts 0 unstarted records without a request
    And the record of the run "theirs" was never read
    And the run request store deleted nothing

  @FDW-4084 @P0 @DataIntegrity
  Scenario: Requests that state no host are counted and logged as an error, and no host takes them up
    Given the stored rows of this host are of the runs
      | run | held until | restarts |
    And a stored request of the run "legacy" states no host
    And a stored request of the run "legacy-two" states no host
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the recovered interrupted runs are ""
    And the record of the run "legacy" was never read
    And the run request store logged the error 22722 once

  @P0 @Etl
  Scenario: A run that was running when the host stopped comes back as interrupted with its restarts, and not as a waiting run
    Given the stored rows of this host are of the runs
      | run         | held until | restarts |
      | running-one |            | 1        |
    And the record of the run "running-one" is "Running", made 20 minutes ago
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the recovered approvals are ""
    And the recovered interrupted runs are "running-one"
    And the recovered interrupted run "running-one" had 1 restart
    And the run request store deleted nothing

  @FDW-10386 @P0 @Etl
  Scenario Outline: A run a cut-off run started is not started again beside it
    Given the stored rows of this host are of the runs
      | run         | held until | restarts |
      | running-one |            | 0        |
      | started-one |            | 0        |
    And the record of the run "running-one" is "<parent>", made 20 minutes ago
    And the record of the run "started-one" is "<child>", made 10 minutes ago
    And the run "started-one" was started by the run "running-one"
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered waiting runs are ""
    And the recovered interrupted runs are "running-one"
    And the run request store deleted the row of the run "started-one" only

    Examples:
      | parent      | child       |
      | Running     | Running     |
      | Running     | Scheduled   |
      | Interrupted | Interrupted |

  @P0 @Etl
  Scenario: A run the host marked interrupted when it stopped comes back, so the retry-or-leave rule applies
    Given the stored rows of this host are of the runs
      | run         | held until | restarts |
      | stopped-one |            | 0        |
    And the record of the run "stopped-one" is "Interrupted", made 20 minutes ago
    And no unstarted record is without a stored request
    And every write of the run request store succeeds
    When the run request store recovers
    Then the recovery succeeds
    And the recovered interrupted runs are "stopped-one"
    And the run request store deleted nothing

  @P0 @Security
  Scenario: A run started again acts as the same person, and states the first run of its chain
    Given the run "running-one" acts for the person "66666666-0000-0000-0000-000000000006" and continues the run "aaaaaaaa-0000-0000-0000-000000000001"
    And the tracker answers every run as an open run
    And every write of the run request store succeeds
    When the run "running-one" is started again after 1 restart
    Then the start-again succeeds
    And the new run acts for the person "66666666-0000-0000-0000-000000000006"
    And the one request row inserted states the person "66666666-0000-0000-0000-000000000006"
    And the new run continues the run "aaaaaaaa-0000-0000-0000-000000000001"

  @P0 @DataIntegrity
  Scenario: A run that is not a restart is the first run of the chain its restart states
    Given the tracker answers every run as an open run
    And every write of the run request store succeeds
    When the run "running-one" is started again after 0 restarts
    Then the start-again succeeds
    And the new run continues the run "running-one"
    And the new run acts for no person
    And the one request row inserted states no person

  @P0 @DataIntegrity
  Scenario: Starting a run again stores the new run with one more restart, ends the old run stating the new one, and removes the old request
    Given the tracker answers every run as an open run
    And every write of the run request store succeeds
    When the run "running-one" is started again after 1 restart
    Then the start-again succeeds
    And the new run is of the pipeline of the run "running-one", in its tenant, with "Size" 5
    And the one request row inserted is of the new run with 2 restarts
    And the one execution row inserted is of the new run
    And the transaction started the new run, which continues the run "running-one"
    And the transaction ended the run "running-one" as "Interrupted", stating the new run
    And the run request store deleted the row of the run "running-one" only
    And the run request store made 4 writes

  @FDW-10398 @P0 @DataIntegrity
  Scenario Outline: A run whose new run cannot be stored whole is left as it was
    Given the tracker answers every run as an open run
    And the run request store's writes answer in turn
      | rows       | failure       |
      | <removed>  | <removal>     |
      | 1          | <metrics>     |
      | 1          | <request>     |
      | 1          | <old metrics> |
    When the run "running-one" is started again after 0 restarts
    Then the start-again fails
    And the run request store made <writes> writes
    And no execution item was written

    Examples:
      | removed | removal       | metrics       | request       | old metrics   | writes |
      | 1       | table missing |               |               |               | 1      |
      | 0       |               |               |               |               | 1      |
      | 1       |               | table missing |               |               | 2      |
      | 1       |               |               | table missing |               | 3      |
      | 1       |               |               |               | table missing | 4      |

  @FDW-10398 @P0 @DataIntegrity
  Scenario Outline: An open record under a run ends with it when the run is started again
    Given the tracker answers every run as an open run
    And the run "running-one" has one record under it, "started-one", that is "<state>"
    And every write of the run request store succeeds
    When the run "running-one" is started again after 0 restarts
    Then the start-again succeeds
    And the transaction ended the runs
      | run         | state       |
      | started-one | <end>       |
      | running-one | Interrupted |

    Examples:
      | state            | end         |
      | Running          | Interrupted |
      | Scheduled        | Cancelled   |
      | AwaitingApproval | Cancelled   |

  @FDW-10398 @P0 @DataIntegrity
  Scenario: A record under a run that has ended keeps its end when the run is started again
    Given the tracker answers every run as an open run
    And the run "running-one" has one record under it, "started-one", that is "Completed"
    And every write of the run request store succeeds
    When the run "running-one" is started again after 0 restarts
    Then the start-again succeeds
    And the transaction ended the runs
      | run         | state       |
      | running-one | Interrupted |

  @FDW-10398 @P0 @DataIntegrity
  Scenario: Giving up on a run cancels a run it started that never ran
    Given the tracker answers every run as an open run
    And the run "running-one" has one record under it, "started-one", that is "Scheduled"
    And every write of the run request store succeeds
    When the run request store gives up on the run "running-one" after 3 restarts because "it was already started again 3 times"
    Then the run request store's answer for "running-one" is a success
    And the transaction ended the runs
      | run         | state     |
      | started-one | Cancelled |
    And the run "running-one" was closed once as "Interrupted" with the code "ServerStopped" and the text "it was already started again 3 times"

  @P0 @DataIntegrity
  Scenario: A run with no tenant cannot be started again
    When a run of no tenant is started again after 0 restarts
    Then the start-again fails
    And no execution item was written

  @P0 @DataIntegrity
  Scenario: Giving up on a run closes it with the reason and removes its request, without making a new run
    Given the tracker answers every run as an open run
    And every write of the run request store succeeds
    When the run request store gives up on the run "running-one" after 3 restarts because "it was already started again 3 times"
    Then the run request store's answer for "running-one" is a success
    And the run "running-one" was closed once as "Interrupted" with the code "ServerStopped" and the text "it was already started again 3 times"
    And no request row was inserted
    And the run request store deleted the row of the run "running-one" only

  @FDW-10750 @P0 @DataIntegrity
  Scenario: Giving up on a run whose close is cancelled keeps its request
    Given the tracker answers every run as an open run
    And the close of the run "running-one" is cancelled
    And every write of the run request store succeeds
    When the run request store gives up on the run "running-one" after 3 restarts because "it was already started again 3 times"
    Then the run request store's answer for "running-one" is a cancel
    And the run request store deleted nothing

  @P0 @DataIntegrity
  Scenario: The committed loads of a cut-off run are the destinations that committed rows, with whether they repeat
    Given the run "cut-off" is running with one stage whose committed loads are
      | destination | rows | repeats |
      | Players     | 500  | false   |
      | Players     | 1200 | false   |
      | Teams       | 32   | true    |
      | Empty       | 0    | false   |
    When the committed loads of the run "cut-off" are read
    Then the committed loads are
      | destination | rows | repeats |
      | Players     | 1200 | false   |
      | Teams       | 32   | true    |

  @P0 @DataIntegrity
  Scenario: A run whose records cannot be read is a failure, never an empty answer
    Given the record of the run "gone-one" cannot be read: "gone"
    When the committed loads of the run "gone-one" are read
    Then the committed loads cannot be read
