@FDW-8810 @FDW-8847 @P0 @Pipelines
Feature: The pipeline templates list is complete and says when it could not read a pipeline
  The templates list reads the pipelines in batches the paging settings give, asks each pipeline for its own record, and cuts the page asked for from the templates it found. A
  template is listed wherever it stands among the pipelines, a page says whether another follows, and the total is the number of templates. A pipeline whose record cannot be read
  fails the list, because a shorter list would hide a template; so does a page of pipelines that cannot be read, and so does a missing paging setting. A list asked for a tag on a host
  that does not run the Tags service is refused, and nothing is read (FDW-8857).

  The pipelines and their records are stood in for by a store the scenario states: the two reads of the list (ReadPipelines and ReadRecord) are the places the store answers, which a
  real provider cannot be made to fail on demand.

  Background:
    Given the paging settings give 3 pipelines at a time

  Scenario: A template past the first batch of pipelines is listed
    Given a store of 7 pipelines p1 onward, of which "7" are templates
    When the list is asked for 10 templates from 0
    Then the list succeeds
    And the page from 0 lists "p7"
    And the page from 0 says there is no more
    And the page total is 1

  Scenario: Every pipeline is read once in batches of the setting and no larger batch is asked
    Given a store of 7 pipelines p1 onward, of which "7" are templates
    When the list is asked for 10 templates from 0
    Then the store was read in batches of 3 starting at "0, 3, 6"

  Scenario: A full page of templates says there is more and the last page does not
    Given a store of 9 pipelines p1 onward, of which "1, 3, 5, 7, 9" are templates
    When the list is asked for 2 templates from 0
    And the list is asked for 2 templates from 2
    And the list is asked for 2 templates from 4
    Then the page from 0 lists "p1, p3"
    And the page from 0 says there is more
    And the page from 2 lists "p5, p7"
    And the page from 2 says there is more
    And the page from 4 lists "p9"
    And the page from 4 says there is no more

  Scenario: The page total is the number of templates, not of pipelines
    Given a store of 9 pipelines p1 onward, of which "2, 4, 8" are templates
    When the list is asked for 1 templates from 0
    Then the page total is 3

  @DataIntegrity
  Scenario: A pipeline whose own record cannot be read fails the list and is not left out
    Given a store of 7 pipelines p1 onward, of which "2, 7" are templates
    And the record of "p5" cannot be read
    When the list is asked for 10 templates from 0
    Then the list fails
    And the failure says "the store did not answer for p5"

  @DataIntegrity
  Scenario: A failed read of a page of pipelines is returned as it is
    Given a store of 7 pipelines p1 onward, of which "7" are templates
    And the store cannot answer the batch at 3
    When the list is asked for 10 templates from 0
    Then the list fails
    And the failure says "the store did not answer for the batch at 3"

  @Configuration
  Scenario: A missing paging setting fails the list and nothing is read
    Given the paging settings state no size
    And a store of 7 pipelines p1 onward, of which "7" are templates
    When the list is asked for 10 templates from 0
    Then the list fails
    And nothing was read

  Scenario: A pipeline with no name is never asked for its record and is not a template
    Given a store of 4 pipelines p1 onward, of which "1, 2, 3, 4" are templates
    And the pipeline at place 1 has no name
    When the list is asked for 10 templates from 0
    Then the page from 0 lists "p1, p3, p4"
    And no record was asked for a pipeline with no name

  @FDW-8857 @Tags
  Scenario: A host with no Tags service refuses a list asked for a tag and reads nothing
    Given a store of 7 pipelines p1 onward, of which "7" are templates
    And the request asks for the tag "sb-tag"
    When the list is asked for 10 templates from 0 by the base list's own read
    Then the list fails
    And the failure carries the code "Tags-61309"
    And nothing was read
