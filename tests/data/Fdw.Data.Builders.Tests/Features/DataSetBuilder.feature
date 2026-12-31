@FDW-7507 @P1 @DataIntegrity
Feature: Data set builder
  A data set builder builds a data set from a name, a record type, fields, key fields and sources, and refuses to build one that is missing a part or has a flawed one.
  Converted from DataSetConfigurationBuilderTests (40 tests: 12 are dropped because they only read back a value that was passed through the builder, 28 are converted). The seven scenarios that used to say an absent input was ignored now expect the build to be refused with a coded failure (2026-11-24, FDW-7937); four more cover a missing element inside a list and a field-building function whose field cannot be built.

  Scenario: A data set with everything it needs is built
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the data set is built
    Then the build is accepted
    And the data set's name is "Customers"
    And the number of fields is 2
    And the number of key fields is 1

  Scenario Outline: A data set that is missing a part or has a flawed one is refused
    Given a data set builder with "<situation>"
    When the data set is built
    Then the build is refused

    Examples:
      | situation                                 |
      | no name                                   |
      | a blank name                              |
      | no record type                            |
      | no fields                                 |
      | no key fields                             |
      | two fields of the same name               |
      | a key field that is not one of its fields |

  Scenario: A data set with no stated version takes the version its kind declares
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the data set is built
    Then the build is accepted
    And the data set's version is the one the data set kind declares

  Scenario: A data set built without a category has no category
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the data set is built
    Then the build is accepted
    And the data set has no category

  Scenario: A data set built with only what it needs gets the version "1.0", no category and an id that is not empty
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the data set is built
    Then the build is accepted
    And the data set's version is "1.0"
    And the data set has no category
    And the data set's id is not empty

  Scenario: A data set built with a record type given as a type argument has a record type name that is not blank
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the data set is built
    Then the build is accepted
    And the data set's record type name is not blank

  Scenario: A data set built with a record type given as a type value has a record type name that is not blank
    Given a data set builder with the name "Customers", a record type given as a type value and the key field "Id"
    When the data set is built
    Then the build is accepted
    And the data set's record type name is not blank

  Scenario: Giving no field refuses the build with the code of an absent field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When no field is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21030"

  Scenario: Giving no field-building function refuses the build with the code of an absent field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When no field-building function is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21030"

  Scenario: Giving no list of fields refuses the build with the code of an absent field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When no list of fields is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21030"

  Scenario: A ready-made field marked as key joins the key fields
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a ready-made field "CompanyId" of type "Int32" marked as key is added
    And the key field "CompanyId" is given the key type "Natural"
    And the data set is built
    Then the build is accepted
    And the key fields include "CompanyId"
    And the key field "CompanyId" has the key type "Natural"

  Scenario: A key field given no key type refuses the build with the code of a key type
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a ready-made field "CompanyId" of type "Int32" marked as key is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21036"

  Scenario: A key for a field not marked as key refuses the build
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the key field "Name" is given the key type "Natural"
    And the data set is built
    Then the build is refused with the code "DATASETKEY-20001"

  Scenario: A key type a data set key may not have refuses the build with the code of a key type
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the key field "Id" is given the key type "Foreign"
    And the data set is built
    Then the build is refused with the code "BUILDER-21036"

  Scenario: A calculated field with its type given as a type value is added to the fields
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a calculated field "FullName" of the text type given as a type value, that may hold no value, is added
    And the data set is built
    Then the build is accepted
    And the number of fields is 3

  Scenario: A calculated field with its type given as a type argument is added to the fields
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a calculated field "FullName" of the text type given as a type argument, that may hold no value and has the description "Computed full name", is added
    And the data set is built
    Then the build is accepted
    And the number of fields is 3

  Scenario: A field added to the key fields joins the key fields
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    And the field "CompanyId" of type "Int32" is added, marked as key
    When the key field "CompanyId" is added to the key fields
    And the data set is built
    Then the build is accepted
    And the key fields include "CompanyId"

  Scenario: Giving an empty key field refuses the build with the code of an absent key field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When an empty key field is added to the key fields
    And the data set is built
    Then the build is refused with the code "BUILDER-21031"

  Scenario: A key field that is already a key field is not added twice
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When the key field "Id" is added to the key fields
    And the data set is built
    Then the build is accepted
    And the number of key fields is 1

  Scenario: Several key fields given together are all added
    Given a data set builder with the name "Composite" and a record type
    And the field "Id" of type "Int32" is added, marked as key
    And the field "CompanyId" of type "Int32" is added, marked as key
    When the key fields "Id, CompanyId" are added together
    And the data set is built
    Then the build is accepted
    And the number of key fields is 2
    And the key field "CompanyId" has the key type "Natural"

  Scenario: Giving no list of key fields refuses the build with the code of an absent key field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When no list of key fields is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21031"

  Scenario: A source with the same name as one already there replaces it
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    And the source "Primary" for the connection type "MsSql" with the priority 100 and filter pushdown is added
    When the source "Primary" for the connection type "PostgreSql" with the priority 50 and filter pushdown is added
    And the data set is built
    Then the build is accepted
    And the number of source ids is 1

  Scenario: Giving a source with an empty source name refuses the build with the code of a source without a name
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a source with an empty source name for the connection type "MsSql" with the priority 100 and filter pushdown is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21033"

  Scenario: Giving no list of sources refuses the build with the code of an absent source
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When no list of sources is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21032"

  Scenario: A list of fields holding a field that is not there refuses the build with the code of an absent field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a list of fields holding one field that is not there is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21030"

  Scenario: A list of key fields holding a blank name refuses the build with the code of an absent key field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a list of key fields holding a blank name is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21031"

  Scenario: A list of sources holding a source that is not there refuses the build with the code of an absent source
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a list of sources holding one source that is not there is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21032"

  Scenario: A field-building function whose field cannot be built refuses the build with that field's own code
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a field-building function whose field has no name is added
    And the data set is built
    Then the build is refused with the code "BUILDER-21010"

  Scenario: A field-building function that answers a cancel ends the build as that cancel, never as an absent field
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    When a field-building function that answers a cancel is added
    And the data set is built
    Then the build ends cancelled and is not a failure

  Scenario: A data set builder that was reset no longer builds
    Given a data set builder with the name "Customers", a record type, the key field "Id" and the field "Name"
    And the data set's description is set to "test"
    And the source "Primary" for the connection type "MsSql" with the priority 100 and filter pushdown is added
    When the data set builder is reset
    And the data set is built
    Then the build is refused
