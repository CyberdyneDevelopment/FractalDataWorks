@FDW-9615 @FDW-9606
Feature: A glossary term is filed only under a category everyone who can read it can read
  From FDW 1.9.0 a glossary term no longer opens the category it sits under (FDW-9606): a category is read through its own tenancy or a data set under
  it. A term filed under a category one of its readers cannot read would answer that reader an unsound tree (DATASETS-60002, 500). So a create or
  update that files a term under a category of another tenant or of a narrower organisation is refused (DATASETS-20016, 400), the rule a category's
  parent already meets (FDW-1533). A term is written in the tenant its writer acts in.

  Scenario: A shared term is refused a category of one tenant, is filed under a shared one, and another tenant reads it with its category
    Given a Glossary category of the scenarios' tenant
    And a shared Glossary category
    When a person of the global tenant files a new term under the scenarios' tenant's category
    Then the answer status is 400
    And the answer carries the code DATASETS-20016
    When a person of the global tenant files a new term under the shared category
    Then the answer status is 201
    When a person of another tenant reads the glossary list for the refused term
    Then the answer status is 200
    And the list holds no term
    When a person of another tenant reads the glossary list for the filed term
    Then the answer status is 200
    And the list holds the filed term under the shared category
