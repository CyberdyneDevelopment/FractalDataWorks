@FDW-8979 @FDW-8973 @Documents
Feature: A document can be linked to a target another package owns
  The owning packages declare the kinds of target a document can be linked to (a workspace, a data set, a data store, a pipeline). The record layer asks the domain that owns a
  target whether it is there and current, and which tenant its row states, so a target another tenant owns is not there however the reader sees it. A kind has one source: two that claim it are refused, never merged.

  Background:
    Given the organization's DocumentRecord connection answers the target kinds "Document" and "Record" and the link kind "Replaces"

  Scenario Outline: A link to a kind another package owns is accepted when the target is current in its domain
    Given the "<kind>" "alpha" is current in its domain
    When a document is linked to the "<kind>" "alpha"
    Then the link is accepted

    Examples:
      | kind   |
      | Gadget |
      | Widget |

  Scenario: A link to a target that is not in its domain is refused
    When a document is linked to the "Gadget" "missing"
    Then the link is refused DocumentLinkTargetNotFound

  Scenario: A link to a retired target is refused
    Given the "Gadget" "old" is retired in its domain
    When a document is linked to the "Gadget" "old"
    Then the link is refused DocumentLinkTargetNotFound

  Scenario: A link to a target another tenant owns is refused though the reader sees it current
    Given the "Widget" "theirs" is current in its domain but its row states another tenant
    When a document is linked to the "Widget" "theirs"
    Then the link is refused DocumentLinkTargetNotFound
    And the domain was asked for the "Widget" "theirs"

  Scenario: A kind whose domain cannot check it is a failure of its own, not a missing target
    Given the "Gadget" "alpha" stands unchecked in its domain
    When a document is linked to the "Gadget" "alpha"
    Then the link is refused for the target not being checked

  Scenario: A link to a kind nobody answers is refused, listing the kinds there are
    When a document is linked to the "Gizmo" "alpha"
    Then the link is refused DocumentLinkTargetKindUnknown
    And the refusal lists the kinds "Document, Record, Gadget, Widget" in any order

  Scenario: A domain that cannot be read is a failure of its own, passed up unchanged
    Given the read of the "Gadget" domain fails
    When a document is linked to the "Gadget" "alpha"
    Then the link is refused with the domain's own failure

  Scenario: The layer's own kinds are still answered by the connection
    Given the connection finds the "Document" "contract"
    When a document is linked to the "Document" "contract"
    Then the link is accepted

  Scenario: Two sources that claim one kind are refused, never merged
    Given another source also claims the kind "Gadget"
    When the sources are checked
    Then the check is refused DocumentLinkTargetKindClaimedTwice naming the kind "Gadget" and both sources

  Scenario: A source that claims a kind the connection answers is refused when the store is composed
    Given the connection also answers the target kind "Gadget"
    When a document is linked to the "Gadget" "alpha"
    Then the link is refused DocumentLinkTargetKindClaimedTwice
