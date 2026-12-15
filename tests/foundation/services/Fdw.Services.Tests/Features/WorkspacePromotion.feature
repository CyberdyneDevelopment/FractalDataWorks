@FDW-8982 @FDW-8983
Feature: A person promotes finished data sets and data stores from a Data Development workspace into a Data one, in one move
  A promotion moves what the source workspace owns to the target workspace and records it. Every item and the target are judged before anything is
  written; the whole set is written in one unit, so one refusal moves nothing and the answer lists every refusal. A moved item keeps its id, so its
  versions, lineage, tags and grants are not touched. Each refusal has its own code and message (FDW-8982, plan FDW-8975 section 4).

  These scenarios run the real promotion service, its refusals and its owning-row claim, over a store that keeps a unit's writes apart until the unit commits.
  What the data movers decide of a data set (its stored owner pair, the caller's update permission) is stated here as the refusal a mover answers, with the
  real code: the data movers themselves, and a moved data set read, queried and listed through its new workspace, need a running host and belong to
  Fdw.Services.Data.Scenarios.Tests.

  Background:
    Given a Data Development workspace "Sandbox" that the caller may write
    And a Data workspace "Production" that is Active, in the same tenant, and that the caller may write
    And "Sandbox" owns the data set "Sales" and the data store "SalesStore"

  Scenario: A data set is promoted and keeps its id
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data set "Sales" and "Sandbox" does not
    And the data set "Sales" keeps its id

  Scenario: A data store is promoted
    When the caller promotes the data store "SalesStore" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data store "SalesStore" and "Sandbox" does not

  Scenario: The promotion is recorded under the target, one row for each item, in the same unit
    When the caller promotes the data set "Sales" and the data store "SalesStore" from "Sandbox" to "Production"
    Then "Production" holds one promotion record for "Sales" and one for "SalesStore", each stating the source workspace, the kind, the id, the label, the caller and when
    And the records and the moves were written in one unit that committed
    And the promotions of "Production" list both as arrived, and the promotions of "Sandbox" list both as left

  Scenario: A failure while writing the last item leaves no move and no record
    Given the write of the data store "SalesStore" fails
    When the caller promotes the data set "Sales" and the data store "SalesStore" from "Sandbox" to "Production"
    Then the promotion fails with the failure of that write, passed up unchanged
    And the unit rolled back and "Sandbox" still owns the data set "Sales" and the data store "SalesStore" and no record exists

  Scenario: A set is refused whole when one item is refused
    Given "Sandbox" does not own the data store "OtherStore"
    When the caller promotes the data set "Sales" and the data store "OtherStore" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemNotOwned" naming "OtherStore"
    And "Sandbox" still owns the data set "Sales" and no record exists

  Scenario: Every refusal of the set is listed in one answer
    Given "Sandbox" does not own the data store "OtherStore"
    And the data set "Joined" is owned by "Sandbox" and reads the data set "Sales"
    When the caller promotes the data set "Joined" and the data store "OtherStore" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemNotOwned" naming "OtherStore" and with "PromotionDependencyLeftBehind" naming "Sales"
    And nothing was written

  Scenario: The source workspace is not a Data Development workspace
    Given "Sandbox" is a workspace of a type that holds no development work
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionKindNotAllowed"
    And nothing was written

  Scenario: The target workspace does not accept promotions
    Given "Production" is a workspace of a type that accepts no promotions
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionKindNotAllowed"
    And nothing was written

  Scenario Outline: The target cannot be promoted into
    Given <situation>
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionTargetNotAcceptable"
    And nothing was written

    Examples:
      | situation                                      |
      | "Production" is closed, not Active             |
      | "Production" belongs to another tenant         |
      | "Production" belongs to another organization   |
      | the target is the source workspace itself      |

  Scenario: An item the source does not own
    Given "Sandbox" does not own the data set "Elsewhere"
    When the caller promotes the data set "Elsewhere" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemNotOwned" naming "Elsewhere"
    And nothing was written

  Scenario: An item of a kind that cannot be promoted
    Given "Sandbox" owns the pipeline "Nightly"
    When the caller promotes the pipeline "Nightly" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionKindNotPromotable" naming "Nightly"
    And nothing was written

  Scenario: An item of a promotable kind that this host registers no mover for
    Given "Sandbox" owns the data container "SalesTable", a kind this host registers no mover for
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionKindHasNoMover"
    And nothing was written

  Scenario: A kind that is not registered at all
    When the caller promotes an item of the kind "Nonsense" from "Sandbox" to "Production"
    Then the promotion is refused with "WorkspaceResourceKindUnknown"
    And nothing was written

  Scenario: A data set that reads something the source owns and that is not in the set
    Given the data set "Joined" is owned by "Sandbox" and reads the data set "Sales"
    When the caller promotes the data set "Joined" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionDependencyLeftBehind" naming "Sales"
    And nothing was written

  Scenario: The data set and what it reads are promoted together
    Given the data set "Joined" is owned by "Sandbox" and reads the data set "Sales"
    When the caller promotes the data sets "Joined" and "Sales" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data set "Joined" and the data set "Sales"

  Scenario: A data set whose stored owner is not the source
    Given the data set "Sales" holds the Owns row of "Sandbox" but its stored owner is another workspace
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionOwnerNotReconciled" naming "Sales"
    And "Sandbox" still owns the data set "Sales" and no record exists

  Scenario: The caller may not write the target
    Given the caller may see but not write "Production"
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with the 403 of the access policy, unchanged
    And nothing was written

  Scenario: The caller may not see the target
    Given the caller may not see "Production"
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with the 404 of the access policy, unchanged
    And nothing was written

  Scenario: The owner gate refuses the release of an item
    Given the owner gate of the kind refuses the release of the data store "SalesStore"
    When the caller promotes the data store "SalesStore" from "Sandbox" to "Production"
    Then the promotion is refused with the refusal of the gate, unchanged
    And nothing was written

  Scenario: The caller may not update the data set
    Given the caller holds no update permission on the data set "Sales"
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with the refusal of the data set's update permission, unchanged
    And nothing was written

  Scenario: The request states nothing to promote
    When the caller promotes no item from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionRequestInvalid"
    And nothing was written

  Scenario: An upstream read fails
    Given the read of the workspace "Sandbox" fails
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion fails with the failure of that read, passed up unchanged
    And nothing was written

  Scenario: Two promotions of one item: the second is refused
    Given a second caller promoted the data set "Sales" out of "Sandbox" after this caller read it
    When the caller promotes the data set "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemChanged" naming "Sales"
    And the unit rolled back and nothing was kept

  # FDW-8983: the paths and containers of a shared data store, and the reach order of the writes.
  Scenario: A data container is promoted with the data path it sits in
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" in a data store it does not own
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    When the caller promotes the data path "SalesPath" and the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data path "SalesPath" and the data container "SalesTable"
    And "Sandbox" owns neither the data path "SalesPath" nor the data container "SalesTable"
    And the data path "SalesPath" was written before the data container "SalesTable"

  Scenario: A data path is promoted alone, and its containers stay
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" in a data store it does not own
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    When the caller promotes the data path "SalesPath" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data path "SalesPath" and "Sandbox" does not
    And "Sandbox" still owns the data container "SalesTable"

  Scenario: A data container is promoted alone, with the path it sits in left to another owner
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data container "SalesTable" and "Sandbox" does not

  Scenario: A data container is refused when the data path it sits in is the source's and is not in the set
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" in a data store it does not own
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionDependencyLeftBehind" naming "SalesPath"
    And nothing was written

  Scenario: A data path is refused when the data store it belongs to is the source's and is not in the set
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" of the data store "SalesStore"
    When the caller promotes the data path "SalesPath" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionDependencyLeftBehind" naming "SalesStore"
    And nothing was written

  Scenario: A data path is promoted with the data store it belongs to
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" of the data store "SalesStore"
    When the caller promotes the data path "SalesPath" and the data store "SalesStore" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data path "SalesPath" and "Sandbox" does not
    And "Production" owns the data store "SalesStore" and "Sandbox" does not
    And the data store "SalesStore" was written before the data path "SalesPath"

  Scenario: A data set is promoted with the data container it reads, and the container is written first
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And the data set "Joined" is owned by "Sandbox" and reads the data container "SalesTable"
    When the caller promotes the data set "Joined" and the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion succeeds
    And "Production" owns the data set "Joined" and the data container "SalesTable"
    And the data container "SalesTable" was written before the data set "Joined"

  Scenario: A data set that reads a data container the source owns is refused when the container is not in the set
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And the data set "Joined" is owned by "Sandbox" and reads the data container "SalesTable"
    When the caller promotes the data set "Joined" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionDependencyLeftBehind" naming "SalesTable"
    And nothing was written

  Scenario: The lend rule refuses a caller who may not change the container
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And the caller may not change the data container "SalesTable"
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with the refusal of the lend rule, unchanged
    And nothing was written

  Scenario: One refused container moves none of the set
    Given this host registers the movers of data paths and data containers
    And "Sandbox" owns the data path "SalesPath" in a data store it does not own
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And the caller may not change the data container "SalesTable"
    When the caller promotes the data path "SalesPath" and the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with the refusal of the lend rule, unchanged
    And "Sandbox" still owns the data path "SalesPath" and the data container "SalesTable" and no record exists

  Scenario: Two promotions of one container: the second is refused
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And a second caller promoted the data container "SalesTable" out of "Sandbox" after this caller read it
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemChanged" naming "SalesTable"
    And the unit rolled back and nothing was kept

  Scenario: Items that reach each other in a circle have no write order and are refused
    Given the data sets "Joined" and "Sales" are owned by "Sandbox" and read each other
    When the caller promotes the data sets "Joined" and "Sales" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionRequestInvalid"
    And nothing was written

  Scenario: The set is written in the order of what it reaches, whatever order the request names it
    Given the data set "Joined" is owned by "Sandbox" and reads the data set "Sales"
    When the caller promotes the data sets "Joined" and "Sales" from "Sandbox" to "Production"
    Then the promotion succeeds
    And the data set "Sales" was written before the data set "Joined"

  Scenario: The item that reaches is named first in the request and is still written last
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    And "Sandbox" owns the data container "SalesTable" of the data path "SalesPath"
    And the data set "Joined" is owned by "Sandbox" and reads the data container "SalesTable"
    When the caller promotes the data set "Joined" and the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion succeeds
    And the data container "SalesTable" was written before the data set "Joined"

  Scenario: Items that reach nothing in the set are written in the order the request names them
    Given this host registers the movers of data paths and data containers
    When the caller promotes the data store "SalesStore" and the data set "Sales" from "Sandbox" to "Production"
    Then the promotion succeeds
    And the data store "SalesStore" was written before the data set "Sales"

  Scenario: A path that another workspace owns is refused though the request names the source
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data path "SalesPath"
    When the caller promotes the data path "SalesPath" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemNotOwned" naming "SalesPath"
    And nothing was written

  Scenario: A container that another workspace owns is refused though the request names the source
    Given this host registers the movers of data paths and data containers
    And "Sandbox" does not own the data container "SalesTable"
    When the caller promotes the data container "SalesTable" from "Sandbox" to "Production"
    Then the promotion is refused with "PromotionItemNotOwned" naming "SalesTable"
    And nothing was written

  Scenario: The refusals carry the codes and numbers of the plan
    Then the refusals carry the codes and numbers of the plan
      | code                          | number |
      | PromotionKindNotAllowed       | 20020  |
      | PromotionTargetNotAcceptable  | 20021  |
      | PromotionKindNotPromotable    | 20022  |
      | PromotionRequestInvalid       | 20023  |
      | PromotionItemNotOwned         | 30006  |
      | PromotionDependencyLeftBehind | 41001  |
      | PromotionOwnerNotReconciled   | 41002  |
      | PromotionItemChanged          | 41004  |
      | PromotionKindHasNoMover       | 90020  |
      | DataSetUpdateNotPermitted     | 100009 |
