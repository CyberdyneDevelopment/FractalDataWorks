@FDW-9803 @P0 @Security
Feature: A route that admits anonymous calls is not held to its declared targets
  The target check (AuthorizationTargetPreProcessor) holds a call to the targets its request declares with [AuthorizationTarget], and refuses a
  credential of no known kind with AUTHTARGET-101007 (FDW-9787). A route that admits anonymous calls for the verb served lets anybody in, a caller
  with no credential included, so there is no caller to hold: the check does not run there. Whether the route admits anonymous calls is read from
  the endpoint metadata FastEndpoints writes for each verb of EndpointDefinition.AnonymousVerbs, never from a list of routes and never from a
  compile symbol, so these scenarios hold under every build configuration: the anonymous route stands for a Develop build's AllowAnonymous(),
  the protected route for the same endpoint under Release (FDW-9803).

  Scenario: A route that admits anonymous calls answers a call that carries no credential
    Given an endpoint whose request declares a tenant target
    And the endpoint admits anonymous calls for every verb
    When a call that carries no credential is served by GET
    Then the target check lets the call through

  Scenario: A route that admits anonymous calls is not checked whatever credential the call carries
    Given an endpoint whose request declares a tenant target
    And the endpoint admits anonymous calls for every verb
    When a call whose credential has the authentication type "Bearer" is served by GET
    Then the target check lets the call through

  Scenario: A verb the route does not admit anonymously is still checked
    Given an endpoint whose request declares a tenant target
    And the endpoint admits anonymous calls for GET only
    When a call that carries no credential is served by POST
    Then the target check refuses the call with 403 and the code "AUTHTARGET-101007"

  Scenario: A route that does not admit anonymous calls still refuses a credential of no known kind
    Given an endpoint whose request declares a tenant target
    And the endpoint does not admit anonymous calls
    When a call whose credential has the authentication type "Bearer" is served by GET
    Then the target check refuses the call with 403 and the code "AUTHTARGET-101007"
