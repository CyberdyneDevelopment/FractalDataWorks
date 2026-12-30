@FDW-8831
Feature: The pipeline client lists every template, however many pages the host answers
  The ETL host lists templates a page at a time and says in hasMore whether another page follows. A caller of the client that asks for the templates gets all of them:
  the client asks for the next page, from the count it has read, until the host says none follows. A list that cannot be read to its end is a failure, never a shorter list.

  Scenario: A list of three pages is read to its end
    Given the host answers the templates "alpha" and "beta", and says another page follows
    And the host answers the templates "gamma" and "delta" when asked from 2, and says another page follows
    And the host answers the template "epsilon" when asked from 4, and says no page follows
    When the client lists the templates
    Then the client lists "alpha, beta, gamma, delta, epsilon"
    And the host was asked for "pipelines/templates", "pipelines/templates?skip=2" and "pipelines/templates?skip=4"

  Scenario: A list of one page is read with one request
    Given the host answers the templates "alpha" and "beta", and says no page follows
    When the client lists the templates
    Then the client lists "alpha, beta"
    And the host was asked for "pipelines/templates"

  Scenario: A page that says another follows and holds nothing fails the list
    Given the host answers the templates "alpha" and "beta", and says another page follows
    And the host answers no template when asked from 2, and says another page follows
    When the client lists the templates
    Then the client's list fails with the code "ABSTRACTIONS9-71005"

  Scenario: A page the host cannot answer fails the list with the host's failure
    Given the host answers the templates "alpha" and "beta", and says another page follows
    And the host answers 500 when asked from 2
    When the client lists the templates
    Then the client's list fails
