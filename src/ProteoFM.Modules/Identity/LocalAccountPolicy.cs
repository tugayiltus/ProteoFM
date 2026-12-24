using Microsoft.AspNetCore.Identity;

namespace ProteoFM.Modules.Identity;

/// <summary>Rules for passwords kept by ProteoFM. External passwords are never stored or changed.</summary>
public static class LocalAccountPolicy
{
    public const int MinimumPasswordLength = 12;

    /// <summary>How long a mailed link works. The mail texts name this time.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(1);

    private const int FailedAttemptsBeforeLockout = 5;
    private const int UniqueCharacters = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static void Configure(IdentityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Length protects better than forced character classes.
        options.Password.RequiredLength = MinimumPasswordLength;
        options.Password.RequiredUniqueChars = UniqueCharacters;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = FailedAttemptsBeforeLockout;
        options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;

        // The user name is the e-mail address; international addresses are allowed.
        options.User.AllowedUserNameCharacters = string.Empty;
    }
}
