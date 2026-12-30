@FDW-6221 @FDW-8397 @FDW-9500 @P0 @DataIntegrity
Feature: An evaluation is attached only to a subject that exists
  The data set's and the connection's keys to their subjects are gone from the database (a filtered unique index cannot be referenced, FDW-6221; a
  connection is cited, not held by a foreign key, FDW-8397), so the link asks the citation check, by the container the subject kind declares, before it
  writes. The data set cases attach a QualityNotNull; the connection case attaches a Date evaluation, a type that judges every subject (FDW-9500).

  Scenario Outline: Attach writes the link when the subject exists, and asks for the container its kind cites
    Given a <type> evaluation "Slow"
    And the subject is current
    When "Slow" is attached at the <kind> subject
    Then the attach succeeds
    And one link is written
    And the citation asked for is "<container>"

    Examples:
      | type           | kind       | container       |
      | QualityNotNull | DataSet    | data.DataSet    |
      | Date           | Connection | conn.Connection |

  Scenario Outline: Attach refuses a subject that does not exist, or was retired for its own reason, and writes nothing
    Given a <type> evaluation "Slow"
    And the subject is <state>
    When "Slow" is attached at the <kind> subject
    Then the attach is refused with "<code>"
    And nothing is written

    Examples:
      | type           | kind       | state   | code                      |
      | QualityNotNull | DataSet    | absent  | EvaluationSubjectNotFound |
      | QualityNotNull | DataSet    | retired | EvaluationSubjectRetired  |
      | Date           | Connection | absent  | EvaluationSubjectNotFound |

  Scenario: Attach fails when the citation cannot be checked
    Given a QualityNotNull evaluation "Slow"
    And the citation check fails
    When "Slow" is attached at the DataSet subject
    Then the attach fails
    And nothing is written

  Scenario: Evaluations already on a retired subject still read and come off without asking whether it exists
    Given a QualityNotNull evaluation "Slow"
    And the subject is retired
    And the subject holds a link to "Slow"
    When the evaluations of the DataSet subject are read
    And "Slow" is detached from the DataSet subject
    Then the read and the detach succeed
    And the citation is never asked

  Scenario: Every kind states what it cites, and only the connection and the data set are checked here
    Then every subject kind states what it cites
    And the kinds that cite a container are "Connection, DataSet"
    And the kind "Connection" cites "conn.Connection"
    And the kind "DataSet" cites "data.DataSet"
