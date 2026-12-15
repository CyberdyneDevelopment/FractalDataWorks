@FDW-9639 @FDW-2060 @FDW-3784 @FDW-3880 @Etl @P0
Feature: Each stage's record is completed when its stage ends
  A tracked run records a level as one record for each stage number (FDW-2060). The executor tells when each stage has ended: every component of
  the stage has finished. The stage's record is completed then, through the run's buffered reporter, with the end of the stage's last component as
  its end, before the next stage starts (FDW-9639). The end of the flow ends only a record still open, with the flow's end, and logs each one it had
  to end; a record already ended is not written again. A stopped flow keeps its rules: a cancelled stage is closed Cancelled (FDW-3784), and a stage
  stopped with the host is left open for the host (FDW-3880). The run reports as in ExecutionFlowReports.feature: through its generated writer, over
  the real reporter, over a tracker that keeps what it is asked.

  Scenario: A stage's record shows Completed with its own end time before the flow ends
    When a tracked level runs the source "A" into the sink "first" in stage 1, and the component "probe" in stage 2
    Then the level succeeded
    And when "probe" ran, the record "Stage 1" was already completed
    And the record "Stage 1" ended when its last component ended, no later than "probe" started
    And the record "Stage 2" ended when its last component ended
    And each stage record was ended once
    And the level's end logged no record it had to end

  Scenario: A stage left open is closed at the flow's end and logged
    When a tracked level runs the source "A" into the sink "first" in stage 1, and the component "probe" in stage 2, on an executor that does not tell when a stage ends
    Then the level succeeded
    And the records "Stage 1 | Stage 2" were completed with the level's end, after every component ended
    And each stage record was ended once
    And the level's end logged "StageClosedAtFlowEnd" 2 times, at Warning

  Scenario: A stage whose component fails is failed when it ends, and no later stage is opened
    When a tracked level runs the failing component "boom" in stage 1, and the component "probe" in stage 2
    Then the level failed
    And the record "Stage 1" was failed once
    And the record "Stage 1" ended when its last component ended
    And no record "Stage 2" was opened
    And the level's end logged no record it had to end
