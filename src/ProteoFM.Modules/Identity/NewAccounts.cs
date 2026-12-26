using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Creates the local account of a person whose link came by mail.</summary>
public sealed class NewAccounts(UserManager<User> users, TimeProvider clock)
{
    /// <summary>The message proves the address, so the account needs no further confirmation.</summary>
    /// <param name="id">The id of the new person, which the database session already carries.</param>
    /// <param name="email">The proven address. It is also the user name.</param>
    /// <param name="displayName">The name that the person typed.</param>
    /// <param name="password">The password that the person typed.</param>
    /// <param name="takenCode">The refusal when the account came into being elsewhere a moment ago.</param>
    /// <param name="language">The language that the person chose on the page, or null without a choice.</param>
    /// <param name="phone">A number that the person has confirmed with a code, or null.</param>
    public async Task<User> CreateAsync(Guid id, string email, string? displayName, string? password, string takenCode,
        string? language = null, string? phone = null)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("displayName", displayName, Lengths.Name);
        if (string.IsNullOrEmpty(password))
        {
            errors["password"] = ["required"];
        }

        errors.CheckOptionalLanguage("language", language);
        RejectedException.ThrowIfAny(errors);
        var user = new User
        {
            Id = id,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = displayName!.Trim(),
            Locale = language,
            PhoneNumber = phone,
            PhoneNumberConfirmed = phone is not null,
            CreatedAt = clock.GetUtcNow(),
        };
        try
        {
            AccountChanges.RequireAccepted(await users.CreateAsync(user, password!));
            return user;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new RejectedException(RejectionKind.Conflict, takenCode);
        }
    }
}
