@FDW-8596
Feature: A data set save checks the columns its sources read against their containers
  Every save of a data set is prepared before its unit opens (IConfigurationWritePreparer): each source that states a data store and a container is read
  from that store's container, so a column the container does not have and a join pair whose two columns are of unlike types are refused with their
  own codes, naming the column or the pair. A data set whose columns exist and whose pairs are alike saves as before.

  Background:
    Given the data store "WalkStore" has a path "walk" with the container "WalkLeft" of columns "Id:Int32, K1:Int32, K2:String"
    And the path "walk" of "WalkStore" has the container "WalkRight" of columns "Id:Int32, RK1:Int32, Note:"

  Scenario: A source column the container does not have is refused, naming the source and the column
    Given a data set "ZzColumns" whose source "Left" reads "WalkLeft" mapping "LId" to "Id" and "LMissing" to "Missing"
    When the data set's save is prepared
    Then the save is refused with the code "DATASETS-20049"
    And the refusal says "source 'Left' reads column 'Missing'"
    And the refusal says "container 'WalkLeft'"

  Scenario: A join pair of unlike types is refused, naming the pair and both types
    Given a data set "ZzJoin" whose source "Left" reads "WalkLeft" mapping "LK1" to "K1" and "LK2" to "K2"
    And its source "Right" reads "WalkRight" mapping "RK1" to "RK1" and "RId" to "Id"
    And its sources "Left" and "Right" are joined on "LK1" with "RK1" and on "LK2" with "RId"
    When the data set's save is prepared
    Then the save is refused with the code "DATASETS-20050"
    And the refusal says "column pair 2"
    And the refusal says "'LK2' is String and 'RId' is Int32"

  Scenario: A data set whose columns exist and whose pairs are alike is prepared and its write goes ahead
    Given a data set "ZzJoin" whose source "Left" reads "WalkLeft" mapping "LK1" to "K1" and "LId" to "Id"
    And its source "Right" reads "WalkRight" mapping "RK1" to "RK1" and "RId" to "Id"
    And its sources "Left" and "Right" are joined on "LK1" with "RK1" and on "LId" with "RId"
    When the data set's save is prepared
    Then the save is prepared
    And the store "WalkStore" was read narrowed to the containers "WalkLeft, WalkRight"

  Scenario: A pair whose column states no portable type is not judged, and the save goes ahead
    Given a data set "ZzJoin" whose source "Left" reads "WalkLeft" mapping "LK2" to "K2" and "LId" to "Id"
    And its source "Right" reads "WalkRight" mapping "RNote" to "Note" and "RId" to "Id"
    And its sources "Left" and "Right" are joined on "LK2" with "RNote" and on "LId" with "RId"
    When the data set's save is prepared
    Then the save is prepared

  Scenario: A store read that fails for a reason other than a missing store stops the save with that failure
    Given a data set "ZzColumns" whose source "Left" reads "WalkLeft" mapping "LId" to "Id" and "LK1" to "K1"
    And the read of the data store "WalkStore" fails
    When the data set's save is prepared
    Then the save is refused with the store's failure

  Scenario: A data set written into a unit the caller opened, which no save prepared, is refused
    Given a data set "ZzColumns" whose source "Left" reads "WalkLeft" mapping "LId" to "Id" and "LK1" to "K1"
    When the data set is written without being prepared
    Then the write is refused with the code "DATA-91780"
