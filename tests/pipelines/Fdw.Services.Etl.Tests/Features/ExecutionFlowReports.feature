@FDW-1602 @FDW-9639 @Etl @P0
Feature: What a tracked run's flow reports to its execution record
  Each step of a tracked run is a stage under the run. A data flow's stage carries an event for each component and each link, the flow's
  totals, the rows its error outputs rejected and what each destination committed. A record that cannot be written never fails the run
  (FDW-1602). The reporter is of one run in one tenant, and the tracker opens each stage it is asked for. The run reports through the writer
  generated from IFlowReporter's [Buffered] (FDW-9639): the records are written in the background, in the order reported; the run makes each
  step's id and names it in every record of the step; what is written is read once the writer's seam says the records reported so far are
  written. "The stage" is the record of a step "work" at the top of the run.

  Scenario: A step of the run is a stage under the run that goes running
    When the step "load" starts at the top of the run
    Then the tracker was asked to open the step's stage with the id the run made for it
    And the tracker opened one stage "load" in the tenant, under the run
    And the stage went Running once

  Scenario: A step inside another is a stage under that stage
    When the step "inner" starts inside the stage
    Then the tracker opened one stage "inner" in the tenant, under the stage

  Scenario: A stage that cannot be created is logged, and the run is not failed
    Given the tracker cannot open a stage: "the store is not named"
    When the step "load" starts at the top of the run
    Then the tracker was asked to open the step's stage with the id the run made for it
    And the reporter logged "ReportNotWritten" once, at Warning

  Scenario: A successful step completes, a failed one fails, and a cancelled one is closed as cancelled
    When the stage's step succeeds
    And the stage's step fails: "the load failed"
    And the stage's step is cancelled
    Then the stage was completed once as succeeded with the code "Completed"
    And the stage was completed once as failed with the code "Failed" and the text "the load failed"
    # Why Close (FDW-3784): Complete(false, ...) leaves a record Failed, and a cancelled step did not fail.
    And the stage was closed once as "Cancelled" with the code "Cancelled"
    And the stage was never completed as failed with the code "Cancelled"

  Scenario: A step's end keeps the time the run stated, not the time it is written
    When the stage's step succeeds, having ended at "2026-11-04T12:00:05Z"
    Then the stage was closed once, with the end time "2026-11-04T12:00:05Z"

  Scenario: A cancelled step's end keeps the time the run stated
    When the stage's step is cancelled, having ended at "2026-11-04T12:00:07Z"
    Then the stage was closed once, with the end time "2026-11-04T12:00:07Z"

  Scenario: A data flow records an event for each component and each link, with their numbers
    Given the flow's links
      | from | output | to  | input | rows | batches | bytes |
      | src  | output | dst | input | 10   | 4       | 160   |
    And the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | dst       | 1       | 2     | true      |       |
      | src       | 0       | 1     | true      |       |
    And the flow ran for 2000 milliseconds
    When the flow finishes on the stage
    Then the events recorded on the stage are "component.finished, component.finished, link.finished, flow.totals"
    And the stage's events were written in one batch
    And the components were recorded in the order "src, dst"
    And the component "src" states "rowsOut" at 10
    And the component "src" states "succeeded" as true
    And the component "dst" states "rowsOut" at 0
    And the link to "dst" states "rows" at 10
    And the link to "dst" states "batches" at 4

  Scenario: A component event carries the stage number only when the component has one
    Given the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | early     | 0       | 1     | true      |       |
      | later     | 1       | 2     | true      | 2     |
    And the flow ran for 1000 milliseconds
    When the flow finishes on the stage
    Then the component "early" states no "stage"
    And the component "later" states "stage" as the stage number 2

  Scenario: The component that caused a failure is marked failed and the others are not
    Given the flow's links
      | from | output | to       | input | rows | batches | bytes |
      | src  | output | validate | input | 7    | 2       | 56    |
    And the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | src       | 0       | 1     | false     |       |
      | validate  | 0       | 1     | false     |       |
    And the component "validate" caused the failure
    And the flow ran for 1000 milliseconds
    When the flow finishes on the stage
    Then the component "src" states "failed" as false
    And the component "validate" states "failed" as true

  Scenario: What a destination has committed is recorded as an event on its stage
    When the stage records what its destination committed
      | destination | rows | target emptied | whole set | repeats to the same result |
      | dst         | 1200 | true           | false     | true                       |
    Then the events recorded on the stage are "destination.committed"
    And the "destination.committed" event has the text "Destination 'dst' has committed 1200 row(s)"
    And the "destination.committed" event states "destination" as "dst"
    And the "destination.committed" event states "rowsCommitted" at 1200
    And the "destination.committed" event states "targetEmptied" as true
    And the "destination.committed" event states "wholeSet" as false
    And the "destination.committed" event states "repeatsToSameResult" as true

  Scenario: A component that neither succeeded nor caused the failure is marked cancelled
    Given the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | done      | 0       | 1     | true      |       |
      | broke     | 0       | 1     | false     |       |
      | cut       | 0       | 1     | false     |       |
    And the component "broke" caused the failure
    And the flow ran for 1000 milliseconds
    When the flow finishes on the stage
    Then the component "done" states "cancelled" as false
    And the component "broke" states "cancelled" as false
    And the component "cut" states "cancelled" as true

  Scenario: The rows an error output carried are recorded as a count and their reasons, with no row
    Given the component "check" rejected 5 rows through "bad", for the reasons
      | reason | count |
      | Big    | 4     |
      | Odd    | 1     |
    And the flow ran for 1000 milliseconds
    When the flow finishes on the stage
    Then one "rows.rejected" event was recorded
    And the "rows.rejected" event has the text "Component 'check' rejected 5 row(s) through 'bad'"
    And the "rows.rejected" event states "component" as "check"
    And the "rows.rejected" event states "output" as "bad"
    And the "rows.rejected" event states "count" at 5
    And the "rows.rejected" event states no "rows"
    And the "rows.rejected" event states no "kept"
    And the "rows.rejected" event states the reasons
      | reason | count |
      | Big    | 4     |
      | Odd    | 1     |

  Scenario: A report that rejected nothing records no rejection event
    Given the flow ran for 1000 milliseconds
    When the flow finishes on the stage
    Then no "rows.rejected" event was recorded

  Scenario: Each component records rows in and out and the size it sent on, and each link records its size
    Given the flow's links
      | from  | output | to      | input | rows | batches | bytes |
      | src   | output | check   | input | 10   | 3       | 400   |
      | check | output | dst     | input | 8    | 2       | 320   |
      | check | bad    | rejects | input | 2    | 1       | 80    |
    And the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | src       | 0       | 1     | true      |       |
      | check     | 0       | 2     | true      |       |
      | dst       | 0       | 2     | true      |       |
      | rejects   | 0       | 2     | true      |       |
    And the component "check" rejected 2 rows through "bad", for the reasons
      | reason | count |
      | Odd    | 2     |
    And the flow ran for 2000 milliseconds
    When the flow finishes on the stage
    Then the component "src" states "rowsIn" at 0
    And the component "src" states "rowsOut" at 10
    And the component "src" states "bytesOut" at 400
    And the component "check" states "rowsIn" at 10
    And the component "check" states "rowsOut" at 10
    And the component "check" states "bytesOut" at 400
    And the component "check" states "rejected" at 2
    And the component "dst" states "rowsIn" at 8
    And the component "dst" states "bytesOut" at 0
    And the links recorded state the bytes "400, 320, 80", in any order

  Scenario: The flow records its totals: rows read, written and rejected, and the size moved
    Given the flow's links
      | from  | output | to      | input | rows | batches | bytes |
      | src   | output | check   | input | 10   | 3       | 400   |
      | check | output | dst     | input | 8    | 2       | 320   |
      | check | bad    | rejects | input | 2    | 1       | 80    |
      | src   | spare  |         |       | 5    | 1       | 200   |
    And the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | src       | 0       | 1     | true      |       |
      | check     | 0       | 2     | true      |       |
      | dst       | 0       | 2     | true      |       |
      | rejects   | 0       | 2     | true      |       |
    And the component "check" rejected 2 rows through "bad", for the reasons
      | reason | count |
      | Odd    | 2     |
    And the flow ran for 2500 milliseconds
    When the flow finishes on the stage
    Then the "flow.totals" event states "rowsRead" at 15
    And the "flow.totals" event states "rowsWritten" at 10
    And the "flow.totals" event states "rowsRejected" at 2
    And the "flow.totals" event states "bytesMoved" at 800

  Scenario: A stage counts the links that arrive from earlier stages as rows in, and not as sources or as links it records
    Given the flow's links
      | from  | output | to  | input | rows | batches | bytes |
      | check | output | dst | input | 8    | 2       | 320   |
    And the links arriving from earlier stages
      | from | output | to    | input | rows | batches | bytes |
      | src  | output | check | input | 10   | 3       | 400   |
    And the flow's components, in seconds from its start
      | component | started | ended | succeeded | stage |
      | check     | 0       | 2     | true      | 2     |
      | dst       | 0       | 2     | true      | 2     |
    And the flow ran for 2000 milliseconds
    When the flow finishes on the stage
    Then the component "check" states "rowsIn" at 10
    And 1 "link.finished" event was recorded
    And the "flow.totals" event states "rowsRead" at 0
    And the "flow.totals" event states "rowsWritten" at 8
    And the "flow.totals" event states "bytesMoved" at 320

  @FDW-9639
  Scenario: The records are written in the order the run reported them
    When the destination "dst" commits "100, 200, 300, 400, 500" rows in turn
    Then the destination's commits were recorded in the order "100, 200, 300, 400, 500"

  @FDW-9639
  Scenario: A step under a record that was not written writes nothing, and says so
    Given the tracker cannot open a stage: "the store is not named"
    When the step "outer" starts at the top of the run
    And the step "inner" starts inside the last step
    Then the tracker opened no stage "inner"
    And the reporter logged "ReportUnderUnwritten" once, at Warning

  @FDW-9639
  Scenario: A report on a step that never started writes nothing, and says so
    When the step "inner" starts inside a step that never started
    And a step that never started finishes
    Then the tracker opened no stage
    And the tracker completed no stage
    And the reporter logged "ReportUnderUnwritten" 2 times, at Warning

  @FDW-9639
  Scenario: A report after the end of the run drained the writer is refused, and says so
    Given the stage has started
    When the run ends
    And the stage's step succeeds
    Then the end of the run found 0 records not written
    And the tracker completed no stage
    And the writer logged "CallAfterEnd" once, at Error

  @FDW-9639
  Scenario: A full queue makes a step wait for room, and loses nothing
    Given the run's queue holds 1 record
    And the tracker holds each event until it is let go
    When the destination "dst" commits "100" rows in turn, without waiting
    And the writer is writing it
    And the destination "dst" commits "200, 300" rows in turn, without waiting
    Then the last report waits for room
    When the tracker lets the events go
    Then the destination's commits were recorded in the order "100, 200, 300"

  @FDW-9639
  Scenario: A full queue whose rule is Refuse refuses a report at once, and says so
    Given the run's queue holds 1 record
    And a full queue refuses a report
    And the tracker holds each event until it is let go
    When the destination "dst" commits "100" rows in turn, without waiting
    And the writer is writing it
    And the destination "dst" commits "200, 300" rows in turn, without waiting
    Then every report has returned
    When the tracker lets the events go
    Then the destination's commits were recorded in the order "100, 200"
    And the writer logged "CallRefused" once, at Warning

  @FDW-9639
  Scenario: The end of the run stops waiting at its limit, and says how many records were not written
    Given the run's records wait at most 500 milliseconds to be written at its end
    And the tracker holds each event until it is let go
    When the destination "dst" commits "100, 200" rows in turn, without waiting
    And the run ends
    Then the end of the run found 2 records not written
    And the writer logged that 2 records were not written
    And the writer logged "DrainGaveUp" once, at Warning

  @FDW-9639
  Scenario: Records that wait together are one write of the tracker, and a step that starts and ends in it is written once, already ended
    Given the stage has started
    And the tracker holds each event until it is let go
    When the destination "dst" commits "100" rows in turn, without waiting
    And the writer is writing it
    And the step "a" starts at the top of the run
    And the step "b" starts inside the last step
    And the step "b" succeeds
    And the step "a" succeeds
    And the stage's step succeeds
    And the tracker lets the events go
    Then the tracker wrote together, in one write, 3 records
    And the tracker opened one stage "a" in the tenant, under the run
    And the tracker opened one stage "b" in the tenant, under the step "a"
    And the step "b" was completed once as succeeded
    And the step "a" was completed once as succeeded
    And the stage was completed once as succeeded with the code "Completed"
    And the tracker opened and closed no stage one write at a time after the stage started
    And the destination's commits were recorded in the order "100"

  @FDW-9639
  Scenario: A cancelled run still records its steps Cancelled
    Given the stage has started
    When the run is cancelled and the stage's step is cancelled with the run's token
    And the run ends
    Then the end of the run found 0 records not written
    And the stage was closed once as "Cancelled" with the code "Cancelled"
    And the reporter logged no warning or error
