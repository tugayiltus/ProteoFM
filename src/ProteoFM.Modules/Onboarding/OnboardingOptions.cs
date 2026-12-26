using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Onboarding;

/// <summary>Whether people can open organizations themselves, and the limits against misuse.</summary>
public sealed class OnboardingOptions
{
    public const string Section = "Onboarding";

    /// <summary>False closes registration and opening. The operator still creates organizations with the migrator.</summary>
    public bool Enabled { get; set; }

    [Range(1, int.MaxValue)]
    public int MostOrganizationsPerPerson { get; set; } = 3;

    /// <summary>The time in which the organizations of one person count.</summary>
    [Range(1, 3650)]
    public int PersonWindowDays { get; set; } = 30;

    /// <summary>For an organization that a person opened, in its first days. Counts every message to an
    /// unconfirmed address: invitations, also from an import or sent again, and proofs for a join link.</summary>
    [Range(1, int.MaxValue)]
    public int MostEarlyMessages { get; set; } = 25;

    [Range(1, 365)]
    public int EarlyDays { get; set; } = 7;
}
