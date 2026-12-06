namespace Kalgee.Application.Auth;

/// <summary>Problem codes thrown by the authentication services; listed again in the API catalogue <c>ProblemCodes</c>.</summary>
public static class AuthProblemCodes
{
    public const string InvalidCredentials = "invalid-credentials";
    public const string LoginLocked = "login-locked";
    public const string AccountInactive = "account-inactive";
    public const string CompanySuspended = "company-suspended";
    public const string RefreshTokenInvalid = "refresh-token-invalid";
    public const string RefreshRace = "refresh-race";
    public const string SessionExpired = "session-expired";
    public const string Unauthenticated = "unauthenticated";
    public const string InvalidResetToken = "invalid-reset-token";
    public const string InvalidCurrentPassword = "invalid-current-password";
    public const string EmailTaken = "email-taken";
    public const string MobileTaken = "mobile-taken";
}

/// <summary>Names of the security events of TS-002 step 12.</summary>
public static class SecurityEvents
{
    public const string Login = "login";
    public const string LoginFailed = "login-failed";
    public const string Lockout = "lockout";
    public const string Logout = "logout";
    public const string LogoutAll = "logout-all";
    public const string RefreshReuse = "refresh-reuse";
    public const string PasswordReset = "password-reset";
    public const string PasswordChanged = "password-changed";
    public const string PermissionDenied = "permission-denied";
    public const string CredentialsReset = "credentials-reset";
    public const string ImpersonationStart = "impersonation-start";
    public const string ImpersonationEnd = "impersonation-end";
    public const string SecretSaved = "secret-saved"; // secret-scan:ignore (an event name)
    public const string SecretUsed = "secret-used"; // secret-scan:ignore (an event name)
    public const string DataExport = "data-export";
}
