@FDW-8857 @FDW-8831
Feature: The pipeline templates list keeps the templates that carry a tag
  A person who picks a template from a list narrows it by a tag, as the pipeline list can be narrowed. GET /pipelines/templates?tag= on the ETL host keeps the templates
  that carry every tag stated and leaves out the templates that do not. It answers 200, and the host's Tags service is the one that says which things carry the tag.

  The first scenario calls the ETL host itself (FDW_SCENARIO_ETL_HOST), whose route it is (FDW-8857). The second calls the API host (FDW_SCENARIO_HOST), which forwards the caller's query
  to the ETL host as sent and answers what the ETL host answered (FDW-8831); it used to call the ETL host with no query, so a tag was dropped and the whole list came back. The templates
  and the tag are made on the ETL host in both.

  Background:
    Given a person who may write pipelines

  Scenario: A template that carries the tag is listed and a template that does not is left out
    Given a tag of the person's organization
    And a template pipeline that carries the tag
    And a template pipeline that does not carry the tag
    When the person lists the templates that carry the tag
    Then the templates answer is 200
    And the templates list holds the template that carries the tag
    And the templates list does not hold the template that does not carry it

  Scenario: The API host passes the tag on and answers the ETL host's list
    Given a tag of the person's organization
    And a template pipeline that carries the tag
    And a template pipeline that does not carry the tag
    When the person lists the templates that carry the tag through the API host
    Then the templates answer is 200
    And the templates list holds the template that carries the tag
    And the templates list does not hold the template that does not carry it
