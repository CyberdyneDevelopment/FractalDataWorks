# Message code splits (FDW-7335)

The load validator's soft-delete check carried ten failure reasons as text under one coded message, so one code covered different failures.
Each reason now has its own coded message in the Validation category (2xxxx, HTTP 400). Where [FDW-6952](code-splits-FDW-6952.md) already
gave the command layer's soft-delete options a code for the same reason, the validator answers that message, whole, and no new code is
made for it. A consumer that matches on the old code must match the new ones. The old code is gone.

## PIPELINELOAD-20023 `PipelineLoadLog.SoftDeleteOptionsInconsistent` (a load row's soft delete and stage)

The soft delete a load row states (`PipelineLoadValidator.ValidateSoftDelete`):

| New code | Method | Reason |
|---|---|---|
| PIPELINELOAD-20037 | `PipelineLoadLog.SoftDeleteModeMissing` | soft-delete options are stated with no soft delete mode |
| CMDDATA-22080 | `SoftDeleteOptionsLog.FlagColumnUnnamed` | no deleted-flag column |
| PIPELINELOAD-20038 | `PipelineLoadLog.DeletedFlagValueMissing` | no value to set the deleted-flag column to |
| PIPELINELOAD-20039 | `PipelineLoadLog.AbsentFromStageStated` | the load states AbsentFromStage, the sweep an AbsentFromSource load runs |
| CMDDATA-22095 | `SoftDeleteOptionsLog.MarkerIncomplete` | a mode that needs a marker (MarkerMatches) states none |
| CMDDATA-22083 | `SoftDeleteOptionsLog.MarkerNotTaken` | a mode that takes no marker (FilterMatches, AbsentFromSource) states one |

The stage of a load that stages its keys, an absent-from-source soft delete into a database (`PipelineLoadValidator.ValidateStage`):

| New code | Method (`PipelineLoadLog`) | Reason |
|---|---|---|
| PIPELINELOAD-20040 | `StageNotTaken` | a stage container, stage key column or rejected-rows rule on a load that stages no keys |
| PIPELINELOAD-20041 | `StageContainerMissing` | no stage container |
| PIPELINELOAD-20042 | `StageKeyColumnMissing` | no stage key column |
| PIPELINELOAD-20043 | `SweepRejectedRowsRuleMissing` | no rejected-rows rule (Refuse or Proceed) |

The PIPELINELOAD messages say which load, as before. The CMDDATA messages are the command layer's own and do not. A graph destination's
problem still carries the destination and the setting in its path (`components/<name>/settings/softDeleteMode` or `.../stageContainer`).

These answers are unchanged: PIPELINELOAD-20016 (a soft delete on a kind that takes none), 20021 (a marker column without its value, or the
reverse), 20022 (a mode that is not a soft delete mode) and 20034 (a rejected-rows rule that is not one).

Numbers 20028, 20029 and 20033 of PIPELINELOAD are retired and are not taken again, so the new codes start at 20037.
