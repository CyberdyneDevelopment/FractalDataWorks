@FDW-8984 @P1 @Workspaces
Feature: A promoted thing shows where it came from, and is discussed from the workspace it is in
  A promotion moves a data set, store or container out of a workspace that holds development work into one that accepts it, and keeps its Id. Its
  discussion stays in the workspace it was raised in, so reading what was said about the thing asks every workspace it has been in, as the reader: a
  workspace the reader may not view leaves its notes out and is not said to exist. The thing answers where it came from, a promotion is refused while
  a question about an item in it is not answered, and the workspace's readiness counts its open questions and its documents.

  The steps run the real promotion reader, discussion reader, open-question refusal and readiness counts over workspaces, promotion records, notes and
  documents held in memory. The data set, store and container routes ask the same promotion reader for their promoted-from, so the kinds are read here
  through it.

  Background:
    Given a Data Development workspace "Sketch" and a Data workspace "Reporting"

  Scenario Outline: A promoted thing answers where it came from
    Given the <kind> "<thing>" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    When "<thing>" is read by someone who may view "Sketch"
    Then it was promoted from "Sketch" by "Ada" on "2026-12-01"

    Examples:
      | kind          | thing     |
      | DataSet       | Orders    |
      | DataStore     | Warehouse |
      | DataContainer | Shipments |

  Scenario: A thing that was never promoted answers none
    Given the DataSet "Budget" is owned by "Reporting"
    When "Budget" is read by someone who may view "Reporting"
    Then it answers no promoted-from

  Scenario: A hidden source names nobody
    Given the DataSet "Orders" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    When "Orders" is read by someone who may not view "Sketch"
    Then it answers that it was promoted and names no workspace, nobody and no time

  Scenario: The permanent workspace reads what was said about the promoted thing in both workspaces
    Given the DataSet "Orders" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    And "Sketch" holds the note "Is this the booking date?" about "Orders"
    And "Reporting" holds the note "Booking date confirmed" about "Orders"
    When the notes about "Orders" are read from "Reporting" by someone who may view every workspace
    Then the notes are "Booking date confirmed" from "Reporting" and "Is this the booking date?" from "Sketch"

  Scenario: A thing promoted twice answers the discussion of every workspace it passed through
    Given a Data Development workspace "Scratch"
    And the DataSet "Orders" was promoted from "Scratch" into "Sketch" by "Ada" on "2026-11-20"
    And the DataSet "Orders" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    And "Scratch" holds the note "First draft" about "Orders"
    And "Sketch" holds the note "Second draft" about "Orders"
    When the notes about "Orders" are read from "Reporting" by someone who may view every workspace
    Then the notes are "Second draft" from "Sketch" and "First draft" from "Scratch"

  Scenario: A reader with no view of the source sees nothing of its notes and nothing that says they exist
    Given the DataSet "Orders" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    And "Sketch" holds the note "Is this the booking date?" about "Orders"
    And "Reporting" holds the note "Booking date confirmed" about "Orders"
    When the notes about "Orders" are read from "Reporting" by someone who may view only "Reporting"
    Then the notes are "Booking date confirmed" from "Reporting"
    And nothing in the answer mentions "Sketch"

  Scenario: A viewing decision that cannot be made ends the read as it is
    Given the DataSet "Orders" was promoted from "Sketch" into "Reporting" by "Ada" on "2026-12-01"
    And "Sketch" holds the note "Is this the booking date?" about "Orders"
    When the notes about "Orders" are read from "Reporting" and whether the reader may view "Sketch" cannot be decided
    Then the read is refused with the code named "WorkspaceAccessUndetermined"

  Scenario Outline: A subject stated by half is refused
    When the notes of "Reporting" are asked for with <stated>
    Then the read is refused with the code named "WorkspaceSubjectFilterIncomplete"
    And the refusal says the "<missing>" is not stated

    Examples:
      | stated              | missing      |
      | a subject kind only | subject id   |
      | a subject id only   | subject kind |

  Scenario: A promotion with an unanswered question is refused whole, each question listed
    Given the DataSet "Orders" is owned by "Sketch"
    And the DataContainer "Shipments" is owned by "Sketch"
    And "Sketch" holds the unanswered question "Is this the booking date?" about "Orders"
    And "Sketch" holds the unanswered question "Why two keys?" about "Shipments"
    When "Orders" and "Shipments" are judged for promotion from "Sketch" into "Reporting"
    Then the promotion is refused with the code "PromotionOpenQuestions"
    And the refusal lists the questions "Is this the booking date?" and "Why two keys?" by their notes, not their text

  Scenario: A question about a thing that is not in the promotion does not refuse it
    Given the DataSet "Orders" is owned by "Sketch"
    And the DataContainer "Shipments" is owned by "Sketch"
    And "Sketch" holds the unanswered question "Why two keys?" about "Shipments"
    When "Orders" is judged for promotion from "Sketch" into "Reporting"
    Then the promotion is not refused for questions

  Scenario: An answered question, and a reply, do not refuse a promotion
    Given the DataSet "Orders" is owned by "Sketch"
    And "Sketch" holds the question "Is this the booking date?" about "Orders" answered
    And "Sketch" holds the reply "Yes, it is" about "Orders"
    When "Orders" is judged for promotion from "Sketch" into "Reporting"
    Then the promotion is not refused for questions

  Scenario: A host that does not require answers promotes with a question open
    Given the setting PromotionRequiresQuestionsAnswered is off
    And the DataSet "Orders" is owned by "Sketch"
    And "Sketch" holds the unanswered question "Is this the booking date?" about "Orders"
    When "Orders" is judged for promotion from "Sketch" into "Reporting"
    Then the promotion is not refused for questions

  Scenario: Readiness counts the workspace's own open questions and documents
    Given the DataSet "Orders" is owned by "Sketch"
    And the DataContainer "Shipments" is owned by "Sketch"
    And "Sketch" holds the unanswered question "Is this the booking date?" about "Orders"
    And "Sketch" holds the question "Why two keys?" about "Shipments" answered
    And "Sketch" holds 2 documents and "Reporting" holds 1
    When the readiness of "Sketch" is read by someone who may view it
    Then it counts 1 open question and 2 documents

  Scenario: Readiness leaves the documents count out for a reader who may view the workspace but not read its documents
    Given "Sketch" holds 2 documents and "Reporting" holds 1
    When the readiness of "Sketch" is read by someone who may view it and may not read its documents
    Then it states no documents count
