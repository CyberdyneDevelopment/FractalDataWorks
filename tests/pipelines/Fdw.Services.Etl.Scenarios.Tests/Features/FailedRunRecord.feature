@FDW-11119
Feature: What the record of a failed run keeps
  The record of a run that failed on the database states the error number of the server, and not the server's text or the statement.

  Scenario: A person who reads pipelines reads a failed run
    Given a pipeline of these components
      | name | stage | query                                |
      | read | 1     | SELECT CAST('PLUMMARKER' AS int) AS Value |
    When the pipeline is run
    Then the run ends "Failed"
    And a person who only reads pipelines is answered the run with the error number 245 and without "PLUMMARKER"
