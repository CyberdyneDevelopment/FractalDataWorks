@FDW-9639 @P0
Feature: How many calls of the store a tracking write costs
  A caller holds an execution item once: the tracker reads it for the caller to change, or creates it. A change of a held item reads neither the item
  nor the caller's tenants again, and it is one transaction: the change and its events, the events in one insert (FDW-9639). An update changes the item
  only while it is still in the state the caller holds, and an event number another writer took first is written again after the newest one, up to the
  attempts the Operations option declares; a unit the store ends as a deadlock victim is written again whole, up to the same attempts. The store counts every call: reads, transactions begun, writes and commits. "The job" is a running Job of
  tenant A the system holds; "the stage" is a Stage created Running under it.

  Background:
    Given the store holds a running job of tenant A
    And the tracker writes a batch of events at most 3 times

  Scenario: Holding an item is one read
    When the system holds the job
    Then the tracker made 1 read, began 0 transactions, made 0 writes and committed 0 times
    And the held job does not know its next event number

  Scenario: A step start is one transaction of two writes, and reads nothing
    Given the system holds the job
    When a stage "load" is created Running under the held job
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 2 writes and committed 1 time
    And the stage is stored Running with a start time, under the job, in tenant A
    And the stage's events are "Created, StateChange", numbered from 1
    And the held stage takes 3 as its next event number

  Scenario: A step end is one transaction of one update and one event, and reads nothing
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When the held stage is closed "Completed" with the code "Completed"
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 2 writes and committed 1 time
    And the stage is stored "Completed" with the code "Completed", an end time and a duration
    And the stage's events are "Created, StateChange, StateChange", numbered from 1
    And the held stage takes 4 as its next event number

  Scenario: A step end keeps the end time the caller states, and measures its duration to it
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When the held stage is closed "Completed" with the code "Completed", having ended 5 seconds after it started
    Then the tracker answers a success
    And the stage is stored ended 5 seconds after it started, with a duration of 5000 milliseconds

  Scenario: A step end with no end time is refused, and writes nothing
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When the held stage is closed "Completed" with the code "Completed" and no end time
    Then the tracker refuses it with the code "OPERATIONS-29640"
    And the tracker made 0 reads, began 0 transactions, made 0 writes and committed 0 times
    And the stage is stored "Running" with no code

  Scenario: A batch of events is one insert, numbered from the held item's next number
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When 5 events are recorded on the held stage
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 1 write and committed 1 time
    And the last insert held 5 events numbered from 3
    And the held stage takes 8 as its next event number

  Scenario: More events than one insert takes are several plain inserts in one transaction
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When 250 events are recorded on the held stage
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 3 writes and committed 1 time
    And the last insert held 50 events numbered from 203
    And the held stage takes 253 as its next event number

  Scenario: A batch on an item others also write reads its newest number once
    Given the system holds the job
    When 2 events are recorded on the held job
    Then the tracker answers a success
    And the tracker made 1 read, began 1 transaction, made 1 write and committed 1 time
    And the last insert held 2 events numbered from 1
    And the held job does not know its next event number

  Scenario: The tracker keeps the Id the caller states
    Given the system holds the job
    When a stage "load" is created Running under the held job with the Id "01936f3a-0000-7000-8000-000000009639"
    Then the tracker answers a success
    And the stage is stored with the Id "01936f3a-0000-7000-8000-000000009639"
    And the held stage has the Id "01936f3a-0000-7000-8000-000000009639"

  Scenario: A stage cannot start in a state that ends it
    Given the system holds the job
    When a stage "load" is created "Completed" under the held job
    Then the tracker refuses it with the code "OPERATIONS-29639"
    And the tracker made 0 reads, began 0 transactions, made 0 writes and committed 0 times

  Scenario: A move of a held item that another writer moved first is refused, logged, and writes nothing
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And another writer moved the stage to "Cancelled"
    When the held stage is closed "Completed" with the code "Completed"
    Then the tracker refuses it with the code "OPERATIONS-49639"
    And the tracker logged "ExecutionStateMoved" once, at Warning
    And the stage is stored "Cancelled" with no code
    And the stage's events are "Created, StateChange", numbered from 1

  Scenario: An event number another writer took is written again after the newest, and each retry is logged
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And another writer gets ahead of the next 2 event inserts
    When 1 event is recorded on the held stage
    Then the tracker answers a success
    And the tracker logged "ExecutionEventNumberTaken" 2 times, at Warning
    And the last insert held 1 event numbered from 5
    And the tracker began 3 transactions and committed 1 time

  Scenario: At the declared number of attempts the batch is refused, and nothing of it is written
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And another writer gets ahead of the next 3 event inserts
    When 1 event is recorded on the held stage
    Then the tracker refuses it with the code "OPERATIONS-49641"
    And the tracker logged "ExecutionEventNumberTaken" 2 times, at Warning
    And the tracker logged "ExecutionEventNumbersSpent" once, at Error
    And the stage holds no event of type "Step"

  Scenario: A step start the store ends as a deadlock victim is written again whole, and the new attempt is logged
    Given the system holds the job
    And the store ends the next 1 event insert as a deadlock victim
    When a stage "load" is created Running under the held job
    Then the tracker answers a success
    And the tracker logged "ExecutionRecordsWrittenAgain" once, at Warning
    And the tracker made 0 reads, began 2 transactions, made 4 writes and committed 1 time
    And the stage's events are "Created, StateChange", numbered from 1

  Scenario: A run and the caller's own rows that are a deadlock victim are written again together, once each
    Given the system holds the job
    And the store ends the next 1 event insert as a deadlock victim
    When a run "Nightly" is written with an own row of its caller
    Then the tracker answers a success
    And the tracker logged "ExecutionRecordsWrittenAgain" once, at Warning
    And the store keeps 1 own row, for the run "Nightly"
    And the workflow "Nightly" is stored with the events "Created", numbered from 1

  Scenario: A batch that is a deadlock victim is written again whole
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And the store ends the next 2 event inserts as a deadlock victim
    When these records are written in one batch:
      | record  | stage   | under   | events | ends      |
      | starts  | extract | the job | 0      | Completed |
      | changes | load    |         | 1      | Completed |
    Then the tracker answers a success
    And the tracker logged "ExecutionRecordsWrittenAgain" 2 times, at Warning
    And the tracker began 3 transactions and committed 1 time
    And the stage "extract" is stored "Completed" under "the job" with the events "Created, StateChange, StateChange", numbered from 1
    And the stage "load" is stored "Completed" under "the job" with the events "Created, StateChange, Step, StateChange", numbered from 1

  Scenario: A batch that is a deadlock victim on every attempt is refused, and nothing of it is written
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And the store ends the next 3 event inserts as a deadlock victim
    When these records are written in one batch:
      | record  | stage   | under   | events | ends      |
      | starts  | extract | the job | 0      | Completed |
      | changes | load    |         | 1      | Completed |
    Then the tracker refuses it with the code "TESTSTORE-81000"
    And the tracker logged "ExecutionRecordsWrittenAgain" 2 times, at Warning
    And the tracker began 3 transactions and committed 0 times
    And no stage "extract" is stored
    And the stage's events are "Created, StateChange", numbered from 1

  Scenario: A commit the store refuses is not tried again, whatever its code says
    Given the system holds the job
    And the store refuses the next commit as a deadlock victim
    When a stage "load" is created Running under the held job
    Then the tracker refuses it with the code "TESTSTORE-81000"
    And the tracker logged "ExecutionRecordsWrittenAgain" 0 times, at Warning
    And the tracker began 1 transaction and committed 1 time

  Scenario: The Operations option declares 3 attempts
    Then the Operations option resolves "ExecutionEventAttempts" to 3

  Scenario: A state change by Id reads the item and its newest number, and writes the update and its event in one transaction
    When the system moves the job to "Paused" by its Id
    Then the tracker answers a success
    And the tracker made 2 reads, began 1 transaction, made 2 writes and committed 1 time
    And the job is stored "Paused"
    And the job's events are "StateChange", numbered from 1

  Scenario: An end by Id reads the item once and writes its result and its state in one update, with its event
    When the system ends the job "Failed" by its Id with the code "Failed"
    Then the tracker answers a success
    And the tracker made 2 reads, began 1 transaction, made 2 writes and committed 1 time
    And the job is stored "Failed" with the code "Failed" and an end time
    And the job's events are "StateChange", numbered from 1

  Scenario: An event by Id reads the item and its newest number, and writes the event in one transaction
    When the system records the event "Note" on the job by its Id
    Then the tracker answers a success
    And the tracker made 2 reads, began 1 transaction, made 1 write and committed 1 time
    And the job's events are "Note", numbered from 1

  Scenario: A create by type and name writes the item and its Created event in one transaction
    When the system creates a workflow "Nightly" of tenant A by type and name
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 2 writes and committed 1 time
    And the workflow "Nightly" is stored with the events "Created", numbered from 1

  Scenario: A state change by Id that another writer made first, between the read and the write, is refused and writes nothing
    Given another writer moves the job to "Cancelled" right after the tracker reads it
    When the system moves the job to "Paused" by its Id
    Then the tracker refuses it with the code "OPERATIONS-49639"
    And the job is stored "Cancelled"
    And the job holds no event

  Scenario: An event number another writer took during a state change by Id is written again after the newest, with the change
    Given another writer gets ahead of the next 1 event insert
    When the system moves the job to "Paused" by its Id
    Then the tracker answers a success
    And the tracker logged "ExecutionEventNumberTaken" once, at Warning
    And the job is stored "Paused"
    And the job's events are "Rival, StateChange", numbered from 1

  Scenario: The records of several stages written together are one transaction of three writes
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When these records are written in one batch:
      | record  | stage   | under   | events | ends      |
      | starts  | extract | the job | 0      | Completed |
      | starts  | rows    | extract | 2      | Completed |
      | changes | load    |         | 1      | Completed |
    Then the tracker answers a success
    And the tracker made 0 reads, began 1 transaction, made 3 writes and committed 1 time
    And the stage "extract" is stored "Completed" under "the job" with the events "Created, StateChange, StateChange", numbered from 1
    And the stage "rows" is stored "Completed" under "extract" with the events "Created, StateChange, Step, Step, StateChange", numbered from 1
    And the stage "load" is stored "Completed" under "the job" with the events "Created, StateChange, Step, StateChange", numbered from 1
    And the last insert held 10 events

  Scenario: The same records written one at a time are seven transactions of twelve writes
    Given the system holds the job
    And a stage "load" is created Running under the held job
    When these records are written one at a time:
      | record  | stage   | under   | events | ends      |
      | starts  | extract | the job | 0      | Completed |
      | starts  | rows    | extract | 2      | Completed |
      | changes | load    |         | 1      | Completed |
    Then the tracker made 0 reads, began 7 transactions, made 12 writes and committed 7 times
    And the stage "extract" is stored "Completed" under "the job" with the events "Created, StateChange, StateChange", numbered from 1
    And the stage "rows" is stored "Completed" under "extract" with the events "Created, StateChange, Step, Step, StateChange", numbered from 1
    And the stage "load" is stored "Completed" under "the job" with the events "Created, StateChange, Step, StateChange", numbered from 1

  Scenario: A batch with an end another writer made first is refused whole, and nothing of it is written
    Given the system holds the job
    And a stage "load" is created Running under the held job
    And another writer moved the stage to "Cancelled"
    When these records are written in one batch:
      | record  | stage   | under   | events | ends      |
      | starts  | extract | the job | 0      | Completed |
      | changes | load    |         | 1      | Completed |
    Then the tracker refuses it with the code "OPERATIONS-49639"
    And no stage "extract" is stored
    And the stage is stored "Cancelled" with no code
    And the stage's events are "Created, StateChange", numbered from 1
