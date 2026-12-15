@FDW-7507 @P1 @DataIntegrity
Feature: Field builder
  A field builder builds a field from a name, a data type and a statement of whether the field may hold no value, and refuses to build one that is missing a part or has a flawed one.
  Converted from DataSetFieldConfigurationBuilderTests (28 tests, 30 cases: 10 tests are dropped because they only read back a value that was passed through the builder, 18 tests, 20 cases, are converted).

  Scenario: A field with a name and a type is built
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    When the field is built
    Then the build is accepted
    And the field's name is "CustomerId"
    And the field's type name is "Int32"

  Scenario Outline: A field that is missing its name or its type is refused
    Given a field builder with "<situation>"
    When the field is built
    Then the build is refused

    Examples:
      | situation    |
      | no name      |
      | a blank name |
      | no type      |

  Scenario: A type given as a type argument takes the name of the data type that reads it
    Given a field builder with the name "Name"
    And the field's type is stated by the .NET type string as a type argument
    And the field is marked as optional
    When the field is built
    Then the build is accepted
    And the field's type name is "String"

  Scenario: A type given as a type value takes the name of the data type that reads it
    Given a field builder with the name "Name"
    And the field's type is stated by the .NET type decimal as a type value
    And the field is marked as optional
    When the field is built
    Then the build is accepted
    And the field's type name is "Decimal"

  Scenario Outline: A type name that is not the name of a data type is refused
    Given a field builder with the name "Name"
    And the field's type name is stated as "<type name>"
    When the field is built
    Then the build is refused

    Examples:
      | type name     |
      | System.String |
      | string        |
      | INT32         |

  Scenario: A type that several data types read refuses the build with the code of a type read by many
    Given a field builder with the name "Created"
    And the field is marked as optional
    When the field's type is stated from the date and time type through a type argument
    And the field is built
    Then the build is refused with the code "BUILDER-21035"

  Scenario: A type that no data type reads refuses the build with the code of a type read by none
    Given a field builder with the name "Website"
    And the field is marked as optional
    When the field's type is stated from the web address type through a type value
    And the field is built
    Then the build is refused with the code "BUILDER-21034"

  Scenario: A field marked as key is a key field and is required
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    And the field is marked as key
    When the field is built
    Then the build is accepted
    And the field is a key field
    And the field is required

  Scenario: Marking a required field as optional makes it not required
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    And the field is marked as required
    And the field is marked as optional
    When the field is built
    Then the build is accepted
    And the field is not required

  Scenario: Marking a key field as optional leaves it a key field and required
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    And the field is marked as key
    And the field is marked as optional
    When the field is built
    Then the build is accepted
    And the field is a key field
    And the field is required

  Scenario Outline: A maximum length of zero or less is refused
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    And the field's maximum length is set to <length>
    When the field is built
    Then the build is refused

    Examples:
      | length |
      | 0      |
      | -1     |

  Scenario: A default value given as an object is stored as its text
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    When the field's default value is set to the number 42 given as an object
    And the field is built
    Then the build is accepted
    And the field's default value is "42"

  Scenario: A field builder that was reset no longer builds
    Given a field builder with the name "CustomerId", the .NET type int and marked as optional
    And the field's description is set to "desc"
    And the field is marked as key
    And the field is marked as indexed
    And the field's maximum length is set to 50
    And the field's default value is set to the text "test"
    When the field builder is reset
    And the field is built
    Then the build is refused

  Scenario: A field is built with everything it was given
    Given a field builder with the name "Amount"
    And the field's type is stated by the .NET type decimal as a type argument
    And the field's description is set to "Transaction amount"
    And the field is marked as required
    And the field is marked as indexed
    And the field's maximum length is set to 18
    And the field's default value is set to the text "0"
    When the field is built
    Then the build is accepted
    And the field's name is "Amount"
    And the field's type name is "Decimal"
    And the field's description is "Transaction amount"
    And the field is required
    And the field is indexed
    And the field's maximum length is 18
    And the field's default value is "0"

  Scenario: A field that never states whether it may hold no value is refused
    Given a field builder with the name "CustomerId"
    And the field's type is stated by the .NET type int as a type argument
    When the field is built
    Then the build is refused with the code "BUILDER-21029"

  Scenario: A field states whether it may hold no value by being required, a key or optional
    When fields are built from a name, the type int and these statements:
      | field | statements              |
      | A     | required                |
      | B     | key                     |
      | C     | optional                |
      | D     | key and then optional   |
    Then whether each field may hold no value is:
      | field | may hold no value |
      | A     | no                |
      | B     | no                |
      | C     | yes               |
      | D     | no                |
