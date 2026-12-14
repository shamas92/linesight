namespace ProcessLens.Api.Auth;

/// <summary>ProcessLens roles in ascending privilege order.</summary>
public enum ProcessLensRole
{
    Viewer = 0,
    Operator = 1,
    Admin = 2
}

public sealed class AuthUserOptions
{
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = nameof(ProcessLensRole.Viewer);

    public ProcessLensRole ParsedRole =>
        Enum.TryParse<ProcessLensRole>(Role, ignoreCase: true, out var role) &&
        Enum.IsDefined(role)
            ? role
            : throw new InvalidOperationException(
                $"Auth user '{Username}' has invalid role '{Role}'. " +
                "Valid roles are Viewer, Operator and Admin.");
}

/// <summary>
/// Authentication configuration bound from the <c>Auth</c> section.
/// Example:
/// <code>
/// "Auth": {
///   "Enabled": true,
///   "SigningKey": "at-least-32-characters-from-a-secret-store",
///   "Users": [
///     { "Username": "operator", "PasswordHash": "pbkdf2-sha256$210000$...$...", "Role": "Operator" }
///   ]
/// }
/// </code>
/// When disabled, the API issues a demo-operator token so the UI flow is uniform;
/// that token is not a security boundary and authorization is bypassed.
/// </summary>
public sealed class AuthOptions
{
    public bool Enabled { get; set; }
    public string? SigningKey { get; set; }
    public List<AuthUserOptions> Users { get; set; } = [];

    public void Validate()
    {
        if (!Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SigningKey) || SigningKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Auth:SigningKey must be configured with at least 32 characters " +
                "when Auth:Enabled is true.");
        }

        var usernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var user in Users)
        {
            if (string.IsNullOrWhiteSpace(user.Username))
            {
                throw new InvalidOperationException(
                    "Every Auth:Users entry must have a Username.");
            }
            if (!usernames.Add(user.Username.Trim()))
            {
                throw new InvalidOperationException(
                    $"Auth:Users contains duplicate username '{user.Username}'.");
            }
            _ = user.ParsedRole;
            if (!PasswordHasher.IsWellFormed(user.PasswordHash))
            {
                throw new InvalidOperationException(
                    $"Auth user '{user.Username}' has a malformed PasswordHash. " +
                    "Expected pbkdf2-sha256$iterations$saltBase64$hashBase64.");
            }
        }
    }
}

public sealed record AuthenticatedUser(string Username, ProcessLensRole Role);
