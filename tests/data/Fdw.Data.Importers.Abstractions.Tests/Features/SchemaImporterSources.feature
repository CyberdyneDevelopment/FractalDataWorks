@FDW-7466 @P2 @DataIntegrity
Feature: Schema importer sources and configuration key
  A schema importer checks its source before it reads it: a source with no content is refused with the result code SourceRequired, and a source with content is accepted.
  The configuration key of an importer is "SchemaImporters:" followed by its name.
  Converted from SchemaImporterBaseTests (6 of its 12 tests; the three refusals of a source are the examples of one Scenario Outline).

  Scenario Outline: A source with no content is refused
    Given a schema importer called "TestImporter"
    And <source>
    When the source is checked
    Then the source is refused

    Examples:
      | situation                | source                         |
      | the source is missing    | a source with no value         |
      | the source is empty      | a source with an empty value   |
      | the source is only blank | a source with a blank value    |

  Scenario: A source with content is accepted and reported valid
    Given a schema importer called "TestImporter"
    And a source with the content "Server=localhost"
    When the source is checked
    Then the source is accepted and reported valid

  Scenario: An empty source is refused with the code SourceRequired
    Given a schema importer called "TestImporter"
    And a source with an empty value
    When the source is checked
    Then it is refused with the code "SourceRequired"

  Scenario: The configuration key of an importer is its name behind "SchemaImporters:"
    Given a schema importer called "TestImporter"
    Then its configuration key is "SchemaImporters:TestImporter"
