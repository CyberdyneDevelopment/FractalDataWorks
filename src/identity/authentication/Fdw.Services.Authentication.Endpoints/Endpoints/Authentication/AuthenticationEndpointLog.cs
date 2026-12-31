using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Endpoints;

/// <summary>
/// MessageLogging for authentication endpoint operations.
/// EventId range: 7110-7130
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS4")]
public static partial class AuthenticationEndpointLog<T>
{
    /// <summary>
    /// Logged at Information level when a user authentication attempt begins.
    /// </summary>
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Information,
        Message = "Authenticating user '{username}'")]
    public static partial IGenericMessage AuthenticatingUser(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Information level when authentication succeeds.
    /// </summary>
    [MessageLogging(
        EventId = 11001,
        Level = LogLevel.Information,
        Message = "Authentication succeeded for user '{username}'")]
    public static partial IGenericMessage AuthenticationSucceeded(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Warning level when authentication fails.
    /// </summary>
    [MessageLogging(
        EventId = 51000,
        Level = LogLevel.Warning,
        Message = "Authentication failed for user '{username}'")]
    public static partial IGenericMessage AuthenticationFailed(
        ILogger<T> logger,
        string? username);

    /// <summary>
    /// Logged at Debug level when a token refresh is requested.
    /// </summary>
    [MessageLogging(
        EventId = 11002,
        Level = LogLevel.Debug,
        Message = "Refreshing authentication token")]
    public static partial IGenericMessage RefreshingToken(
        ILogger<T> logger);

    /// <summary>
    /// Logged at Information level when a token is refreshed successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Information,
        Message = "Authentication token refreshed successfully")]
    public static partial IGenericMessage TokenRefreshed(
        ILogger<T> logger);

    /// <summary>
    /// Logged at Warning level when a token refresh fails.
    /// </summary>
    [MessageLogging(
        EventId = 51001,
        Level = LogLevel.Warning,
        Message = "Token refresh failed: {reason}")]
    public static partial IGenericMessage TokenRefreshFailed(
        ILogger<T> logger,
        string reason);

    /// <summary>
    /// Logged at Debug level when a logout is requested.
    /// </summary>
    [MessageLogging(
        EventId = 11004,
        Level = LogLevel.Debug,
        Message = "Logging out user '{username}'")]
    public static partial IGenericMessage LoggingOut(
        ILogger<T> logger,
        string? username);

    /// <summary>
    /// Logged at Information level when a logout completes.
    /// </summary>
    [MessageLogging(
        EventId = 11005,
        Level = LogLevel.Information,
        Message = "Logout completed for user '{username}'")]
    public static partial IGenericMessage LogoutCompleted(
        ILogger<T> logger,
        string? username);

    /// <summary>
    /// Logged at Debug level when user info is being retrieved.
    /// </summary>
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Debug,
        Message = "Getting user info for current user")]
    public static partial IGenericMessage GettingUserInfo(
        ILogger<T> logger);

    /// <summary>
    /// Logged at Debug level when user info is retrieved.
    /// </summary>
    [MessageLogging(
        EventId = 11007,
        Level = LogLevel.Debug,
        Message = "User info retrieved for '{username}'")]
    public static partial IGenericMessage UserInfoRetrieved(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Error level when an exception occurs during authentication operations.
    /// </summary>
    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Error,
        Message = "Authentication exception during '{operation}'")]
    public static partial IGenericMessage AuthenticationException(
        ILogger<T> logger,
        Exception ex,
        string operation);

    /// <summary>
    /// Logged at Warning level when the authentication service is not available.
    /// </summary>
    [MessageLogging(
        EventId = 61000,
        Level = LogLevel.Warning,
        Message = "Authentication service not available: {reason}")]
    public static partial IGenericMessage AuthenticationServiceNotAvailable(
        ILogger<T> logger,
        string reason);

    /// <summary>
    /// Logged at Warning level when the user identity is not found for an authenticated request.
    /// </summary>
    [MessageLogging(
        EventId = 51003,
        Level = LogLevel.Warning,
        Message = "User identity not found in authentication context")]
    public static partial IGenericMessage UserIdentityNotFound(
        ILogger<T> logger);

    // ═══════════════════════════════════════════════════════════════════════════
    // Password operations (7123-7126)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when a password change is requested.
    /// </summary>
    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Trace,
        Message = "Password change requested for user '{username}'")]
    public static partial IGenericMessage PasswordChangeRequested(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Information level when a password is changed successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11009,
        Level = LogLevel.Information,
        Message = "Password changed successfully for user '{username}'")]
    public static partial IGenericMessage PasswordChanged(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Warning level when a password change fails.
    /// </summary>
    [MessageLogging(
        EventId = 51004,
        Level = LogLevel.Warning,
        Message = "Password change failed for user '{username}'")]
    public static partial IGenericMessage PasswordChangeFailed(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Trace level when a password reset is requested by an admin.
    /// </summary>
    [MessageLogging(
        EventId = 11010,
        Level = LogLevel.Trace,
        Message = "Password reset requested for user '{userId}' by admin '{admin}'")]
    public static partial IGenericMessage PasswordResetRequested(
        ILogger<T> logger,
        string userId,
        string admin);

    /// <summary>
    /// Logged at Information level when a password reset is completed.
    /// </summary>
    [MessageLogging(
        EventId = 11011,
        Level = LogLevel.Information,
        Message = "Password reset completed for user '{userId}'")]
    public static partial IGenericMessage PasswordResetCompleted(
        ILogger<T> logger,
        string userId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Personal access token operations (7128-7131)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when creating a personal access token.
    /// </summary>
    [MessageLogging(
        EventId = 11012,
        Level = LogLevel.Trace,
        Message = "Creating personal access token for user '{username}'")]
    public static partial IGenericMessage CreatingPersonalAccessToken(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Information level when a personal access token is created.
    /// </summary>
    [MessageLogging(
        EventId = 11013,
        Level = LogLevel.Information,
        Message = "Personal access token created for user '{username}'")]
    public static partial IGenericMessage PersonalAccessTokenCreated(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Trace level when listing personal access tokens.
    /// </summary>
    [MessageLogging(
        EventId = 11014,
        Level = LogLevel.Trace,
        Message = "Listing personal access tokens for user '{username}'")]
    public static partial IGenericMessage ListingPersonalAccessTokens(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Trace level when revoking a personal access token.
    /// </summary>
    [MessageLogging(
        EventId = 11015,
        Level = LogLevel.Trace,
        Message = "Revoking personal access token '{tokenId}' for user '{username}'")]
    public static partial IGenericMessage RevokingPersonalAccessToken(
        ILogger<T> logger,
        string tokenId,
        string username);

    // ═══════════════════════════════════════════════════════════════════════════
    // Agent key operations (7132-7135)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when creating an agent key.
    /// </summary>
    [MessageLogging(
        EventId = 11016,
        Level = LogLevel.Trace,
        Message = "Creating agent key '{label}'")]
    public static partial IGenericMessage CreatingAgentKey(
        ILogger<T> logger,
        string label);

    /// <summary>
    /// Logged at Information level when an agent key is created.
    /// </summary>
    [MessageLogging(
        EventId = 11017,
        Level = LogLevel.Information,
        Message = "Agent key '{label}' created")]
    public static partial IGenericMessage AgentKeyCreated(
        ILogger<T> logger,
        string label);

    /// <summary>
    /// Logged at Trace level when listing agent keys.
    /// </summary>
    [MessageLogging(
        EventId = 11018,
        Level = LogLevel.Trace,
        Message = "Listing agent keys")]
    public static partial IGenericMessage ListingAgentKeys(
        ILogger<T> logger);

    /// <summary>
    /// Logged at Trace level when deleting an agent key.
    /// </summary>
    [MessageLogging(
        EventId = 11019,
        Level = LogLevel.Trace,
        Message = "Deleting agent key '{keyId}'")]
    public static partial IGenericMessage DeletingAgentKey(
        ILogger<T> logger,
        string keyId);

    // ═══════════════════════════════════════════════════════════════════════════
    // User preference operations (7136-7137)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when getting user preferences.
    /// </summary>
    [MessageLogging(
        EventId = 11020,
        Level = LogLevel.Trace,
        Message = "Getting preferences for user '{username}'")]
    public static partial IGenericMessage GettingUserPreferences(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Trace level when updating user preferences.
    /// </summary>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Trace,
        Message = "Updating preferences for user '{username}'")]
    public static partial IGenericMessage UpdatingUserPreferences(
        ILogger<T> logger,
        string username);

    /// <summary>
    /// Logged at Trace level when the configured sign-in flows are listed for an administrator (FDW-912).
    /// </summary>
    [MessageLogging(
        EventId = 11022,
        Level = LogLevel.Trace,
        Message = "Listed {count} sign-in flows for administration")]
    public static partial IGenericMessage FlowsListed(
        ILogger<T> logger,
        int count);

    /// <summary>
    /// Logged at Information level when an administrator changes who may use a sign-in flow (FDW-912).
    /// </summary>
    [MessageLogging(
        EventId = 11023,
        Level = LogLevel.Information,
        Message = "Administrator asked to {change} sign-in flow '{flowName}'")]
    public static partial IGenericMessage FlowChangeRequested(
        ILogger<T> logger,
        string change,
        string flowName);

    /// <summary>
    /// Logged at Warning level when a sign-in flow change is asked for by a token that names no user (FDW-912).
    /// </summary>
    [MessageLogging(
        EventId = 51005,
        Level = LogLevel.Warning,
        Message = "Change to sign-in flow '{flowName}' refused: the calling token names no user to answer for it")]
    public static partial IGenericMessage FlowChangeCallerUnknown(
        ILogger<T> logger,
        string flowName);

    /// <summary>Logs that the request failed: Password change failed. Verify your current password is correct.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "Password change failed. Verify your current password is correct.", ClientMessage = "Password change failed. Verify your current password is correct.")]
    public static partial IGenericMessage ChangePasswordPasswordChangeFailedVerifyYour(ILogger<T> logger);

    /// <summary>Logs that The request to authentication flow change was refused: the caller is not allowed.</summary>
    [MessageLogging(EventId = 100001, Level = LogLevel.Warning, Message = "The request to authentication flow change was refused: the caller is not allowed", ClientMessage = "You are not allowed to authentication flow change")]
    public static partial IGenericMessage AuthenticationFlowChangeForbidden(ILogger<T> logger);

    /// <summary>Logs that the request to change a sign-in flow was refused: the caller does not administer the platform.</summary>
    [MessageLogging(EventId = 100240, Level = LogLevel.Warning, Message = "The request to change a sign-in flow was refused: the caller is not the platform administrator", ClientMessage = "Changing a sign-in flow requires the platform administrator")]
    public static partial IGenericMessage AuthenticationFlowChangePlatformAdministratorRequired(ILogger<T> logger);

    /// <summary>Logs that The request to change password was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51006, Level = LogLevel.Warning, Message = "The request to change password was refused: the caller is not signed in", ClientMessage = "You must be signed in to change password")]
    public static partial IGenericMessage ChangePasswordNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to get me was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51007, Level = LogLevel.Warning, Message = "The request to get me was refused: the caller is not signed in", ClientMessage = "You must be signed in to get me")]
    public static partial IGenericMessage GetMeNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that the request failed: isEnabled is required: it is the only thing this route changes.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Warning, Message = "isEnabled is required: it is the only thing this route changes.", ClientMessage = "isEnabled is required: it is the only thing this route changes.")]
    public static partial IGenericMessage UpdateAuthenticationFlowIsenabledIsRequiredItIs(ILogger<T> logger);

    /// <summary>Logs that the request failed: permission is required.</summary>
    [MessageLogging(EventId = 20003, Level = LogLevel.Warning, Message = "permission is required.", ClientMessage = "permission is required.")]
    public static partial IGenericMessage SetAuthenticationFlowPermissionPermissionIsRequired(ILogger<T> logger);

    /// <summary>Logs that Authentication flow change was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Authentication flow change was not found, or is not visible to the caller", ClientMessage = "Authentication flow change was not found")]
    public static partial IGenericMessage AuthenticationFlowChangeNotFound(ILogger<T> logger);

    /// <summary>Logs that Me was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "Me was not found, or is not visible to the caller", ClientMessage = "Me was not found")]
    public static partial IGenericMessage GetMeNotFound(ILogger<T> logger);

    /// <summary>Logs that get me failed unexpectedly.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "Get me failed unexpectedly", ClientMessage = "Get me failed unexpectedly")]
    public static partial IGenericMessage GetMeFaulted(ILogger<T> logger);

    /// <summary>Logs that change password failed unexpectedly.</summary>
    [MessageLogging(EventId = 90002, Level = LogLevel.Error, Message = "Change password failed unexpectedly", ClientMessage = "Change password failed unexpectedly")]
    public static partial IGenericMessage ChangePasswordFaulted(ILogger<T> logger);

    /// <summary>Logs that logout failed unexpectedly.</summary>
    [MessageLogging(EventId = 90003, Level = LogLevel.Error, Message = "Logout failed unexpectedly", ClientMessage = "Logout failed unexpectedly")]
    public static partial IGenericMessage LogoutFaulted(ILogger<T> logger);
}
