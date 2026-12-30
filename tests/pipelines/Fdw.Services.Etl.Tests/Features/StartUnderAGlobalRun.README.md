# FDW-7989: the run on the dev hosts

The scenarios in `StartUnderAGlobalRun.feature` (and `Fdw.Operations.Tests/Features/ExecutionItemReach.feature`) run in process. The item's
done-when also asks for a real event-triggered run that starts another pipeline. build-agent runs it on the dev hosts after the merge, once
FDW, reference-servicetypes and the hosts carrying them are deployed. Nothing here was run by its author.

The real outside event FDW has is a **webhook trigger**: an anonymous call proved by its secret, whose run acts as no person, in the tenant of
the trigger's row (`WebhookTriggerEndpoint`). A trigger made in the global tenant therefore gives an event-triggered run in the global tenant.

This run proves the path end to end. It cannot reproduce the old failure, because an item with the empty tenant can no longer be recorded.
The scenarios reproduce that failure.

## What the token needs

One person's token, **acting in the global tenant** (FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF), so the pipelines and the webhook trigger belong to
that tenant. An Admin of the global tenant holds all of these; build-agent issues the token with its helper, and the token is never printed
or written anywhere:

- `pipelines:write`, `pipelines:read`, `pipelines:execute`: save the two pipelines, read the runs, and hold the run role.
- `webhooks:write`, `webhooks:read`, `webhooks:delegate`: make the trigger with its run roles and give it a secret.
- `scripts:write`: only if the data set the pipelines read is a SQL source.

The run role (`FDW_PROOF_RUN_ROLES` of `databases-seed/scripts/dev-run-proofs.sh`) must be one the person holds in the global tenant and must
reach the data set and the sink.

## Steps

1. **The two pipelines**, saved through the API host as the global-tenant person, exactly as case G of `dev-run-proofs.sh` saves them (its
   `save` helper and environment: `FDW_PROOF_DATASET`, `FDW_PROOF_SINK_*`, `FDW_PROOF_RUN_ROLES`):
   - the child `proof-child-<stamp>`: case G's child (a `SetVariable` of `Total` = 42, output `total`);
   - the parent `proof-event-parent-<stamp>`: case G's parent, whose component `ask` is
     `{kind:"ExecutePipeline", settings:{pipeline:<child>, awaitCompletion:true, failOnChildFailure:true, outputs:"total=Got"}}`.
2. **The trigger:** `POST /webhooks` with `{"name":"proof-event-<stamp>","pipeline":"proof-event-parent-<stamp>","enabled":true,"runRoles":[<the run roles>]}`,
   then `POST /webhooks/proof-event-<stamp>/secret`. The answer's `secret` is kept in a shell variable only.
3. **The event:** `POST /etl/webhooks/proof-event-<stamp>` on the **ETL host**, header `X-Webhook-Secret: <secret>`, body `{}`. Expect 202 with the
   run's execution id (the parent's job item).
4. **Wait** until `GET /executions/<id>` answers a terminal state (case G's `wait_state`).

## What it must see

- The parent run: case G's `wait_state` answers `Succeeded`; its execution item is `Completed`, in the global tenant.
- `GET /executions/<id>/children` holds a `Job` item whose parameters state `PipelineName` = the child, in state `Completed`. Its tenant is the
  global tenant and its root is the parent's item. The stage items of the parent's steps are its other children.
- The parent's variable `Got` came back as 42: case G's `FDW_PROOF_OUTPUT_ROWS_COMMAND` prints `total`, `Int32`, `42` for the child's run.
- In the ETL host's log for the run: no `Execution item ... not found`, no `OPERATIONS-21005`, `21006`, `21007` or `91003`.
- In dev's operational store, **no execution item with the empty tenant was recorded after the deploy**:
  `SELECT COUNT(*) FROM ops.ExecutionItem WHERE TenantId = '00000000-0000-0000-0000-000000000000' AND CreatedAt >= '<deploy time>'` answers 0.
  Items recorded so before the deploy are left as they are; the same query without the time lists them.

## Clean-up

Delete the trigger (`DELETE /webhooks/proof-event-<stamp>`) and the two pipelines, as the script's `cleanup` does. Dev is rebuilt freely, so a
failed clean-up is reported and does not block anything.
