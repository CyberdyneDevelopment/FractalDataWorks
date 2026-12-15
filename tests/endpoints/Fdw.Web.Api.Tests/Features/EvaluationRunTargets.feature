@FDW-9867 @P0 @Quality
Feature: A run covers each evaluation on each data set it is attached to
  An evaluation is attached to data sets or to none. A run of an evaluation checks every data set it is on, a run of a data set checks every evaluation on it
  whose type checks a data set, and the counts count each of those pairs. An evaluation on no data set is refused when run and breaks no list and no count.

  Background:
    Given the stored data set "Teams"
    And the stored data set "Players"
    And the "QualityNotNull" evaluation "Names are stated" with the settings "FieldName=Name", attached to nothing

  Scenario: An evaluation on two data sets is a check on each
    Given "Names are stated" is attached to "Teams"
    And "Names are stated" is attached to "Players"
    When the run of "Names are stated" is asked for
    Then the checks are:
      | evaluation       | data set |
      | Names are stated | Players  |
      | Names are stated | Teams    |

  Scenario: An evaluation on no data set is refused when run
    When the run of "Names are stated" is asked for
    Then the run is refused with the code "QUALITY-42004"

  Scenario: An evaluation on no data set is not counted and breaks no count
    Given the "QualityUnique" evaluation "Names are unique" with the settings "FieldName=Name", attached to nothing
    And "Names are unique" is attached to "Teams"
    When every check is counted
    Then the checks are:
      | evaluation       | data set |
      | Names are unique | Teams    |

  Scenario: A run of a data set covers only the evaluations on it that check a data set
    Given the evaluation "In the season" of the type "DateWindow", which does not check a data set
    And "In the season" is attached to "Teams"
    And "Names are stated" is attached to "Teams"
    When the run of the data set "Teams" is asked for
    Then the checks are:
      | evaluation       | data set |
      | Names are stated | Teams    |

  Scenario: An evaluation whose type does not check a data set is refused when run
    Given the evaluation "In the season" of the type "DateWindow", which does not check a data set
    When the run of "In the season" is asked for
    Then the run is refused with the code "QUALITY-22022"

  Scenario: An evaluation that is not stored is refused when run
    When the run of an evaluation that is not stored is asked for
    Then the run is refused with the code "QUALITY-32001"

  Scenario: A data set that is not stored is refused when run
    When the run of a data set that is not stored is asked for
    Then the run is refused with the code "QUALITY-32002"

  Scenario: An evaluation attached to a data set that is gone fails the count
    Given "Names are stated" is attached to "Players"
    And the data set "Players" is removed
    When every check is counted
    Then the run is refused with the code "QUALITY-42003"
