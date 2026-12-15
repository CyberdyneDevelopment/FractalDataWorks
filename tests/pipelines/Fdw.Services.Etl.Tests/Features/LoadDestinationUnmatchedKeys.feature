@FDW-4988 @FDW-9639 @Etl @DataIntegrity
Feature: An update destination reports the keys that matched no row
  An update destination reports the keys that matched no row (FDW-4988): under Fail the batch rolls back and the run fails, naming the count and a
  sample; under Warn the batch commits and the run's records carry the total and up to the sample size of keys. The destination here updates the
  customers A (Ann), B (Bo) and C (Cy) in "Customers" of the store "Store", and the store answers that the first key of each batch matched no row.

  @P0
  Scenario: Under Fail, a batch with an unmatched key rolls back and the run fails
    When the customers are updated under the unmatched keys rule "Fail" with a sample of 5
    Then the update failed, saying "matched no row"
    And the update's failure says "Code=A"
    And the store rolled back
    And the store did not commit
    And every command asked the store for a sample of 5 unmatched keys

  @P0
  Scenario: Under Warn, every batch commits and the records carry the total and a sample
    When the customers are updated under the unmatched keys rule "Warn" with a sample of 1
    Then the update succeeded
    And the store committed 2 times
    And the update destination loaded 2 rows
    And the last commit reported counts 2 unmatched keys
    And the last commit reported samples the keys "A"

  @P0
  Scenario: A sample size of 0 records the count and no key
    When the customers are updated under the unmatched keys rule "Warn" with a sample of 0
    Then the update succeeded
    And the last commit reported counts 2 unmatched keys
    And the last commit reported samples no key
