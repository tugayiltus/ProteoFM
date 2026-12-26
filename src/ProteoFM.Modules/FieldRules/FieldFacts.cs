namespace ProteoFM.Modules.FieldRules;

/// <summary>What is known about one person and one work order when a condition is judged.</summary>
/// <param name="MemberId">The membership of the person.</param>
/// <param name="TeamIds">The teams that the person is in.</param>
/// <param name="DepartmentIds">The departments that the person is in.</param>
/// <param name="Proofs">What the person recorded in this round of work.</param>
/// <param name="HasEvidence">The person added a picture or a document to the work in this round. A signature is none.</param>
/// <param name="HasSound">The person added a sound recording to the work in this round.</param>
/// <param name="Solution">The note about what was done.</param>
/// <param name="Places">The checks of the place of this person in this round.</param>
/// <param name="Now">The time at which the condition is judged.</param>
/// <param name="Releases">The exceptions that other people gave for this work.</param>
/// <param name="FacilityId">The facility that the work belongs to now.</param>
/// <param name="AssetId">The asset that the work names now.</param>
public sealed record FieldFacts(
    Guid? MemberId, IReadOnlyCollection<Guid> TeamIds, IReadOnlyCollection<Guid> DepartmentIds,
    IReadOnlyCollection<FieldProof> Proofs, bool HasEvidence = false, bool HasSound = false, string? Solution = null,
    IReadOnlyCollection<PlaceCheck>? Places = null, DateTimeOffset Now = default,
    IReadOnlyCollection<FieldRuleRelease>? Releases = null, Guid FacilityId = default, Guid? AssetId = null)
{
    /// <summary>So long somebody is believed to be where the check found them.</summary>
    public static readonly TimeSpan PlaceCounts = TimeSpan.FromMinutes(15);

    /// <summary>The code of the refusal, or null when the condition is met.</summary>
    public string? RefusalOf(FieldCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (ReleaseOf(condition) is not null)
        {
            return null;
        }

        if (condition.Kind == FieldConditionKind.Place)
        {
            return RefusalOfPlace(condition);
        }

        return IsMet(condition) ? null : CodeOf(condition.Kind);
    }

    public FieldRuleRelease? ReleaseOf(FieldCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return Releases?.FirstOrDefault(release => release.ConditionId == condition.Id);
    }

    /// <summary>
    /// The refusal as people see it who only look at the work. It does not say where the assigned person was.
    /// </summary>
    public string? NeutralRefusalOf(FieldCondition condition) => RefusalOf(condition) switch
    {
        "field_rule.place_outside" or "field_rule.place_uncertain" => "field_rule.place_required",
        var refusal => refusal,
    };

    /// <summary>
    /// Only the last check counts: whoever left the place does not profit from an earlier one. A check against another asset
    /// or location says nothing about the place where the work is now.
    /// </summary>
    public PlaceCheck? LastPlaceOf(FieldCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var target = PlaceChecker.TargetOf(condition, FacilityId, AssetId);
        return Places?.Where(check => check.ConditionId == condition.Id && check.TargetId == target)
            .MaxBy(check => (check.CheckedAt, check.Id));
    }

    private string? RefusalOfPlace(FieldCondition condition) => LastPlaceOf(condition) switch
    {
        null => "field_rule.place_required",
        { IsAccepted: true } => null,
        { Outcome: PlaceOutcome.Outside } => "field_rule.place_outside",
        { Outcome: PlaceOutcome.Uncertain } => "field_rule.place_uncertain",
        var inside when condition.Stage == FieldStage.Step || Now <= inside.CheckedAt + PlaceCounts => null,
        _ => "field_rule.place_required",
    };

    private static string CodeOf(FieldConditionKind kind) => kind switch
    {
        FieldConditionKind.AllowedGroups => "field_rule.wrong_group",
        FieldConditionKind.AuthorizedPerson => "field_rule.wrong_person",
        FieldConditionKind.LivePicture => "field_rule.live_picture_required",
        FieldConditionKind.Evidence => "field_rule.evidence_required",
        FieldConditionKind.DocumentRead => "field_rule.document_required",
        FieldConditionKind.VideoWatched => "field_rule.video_required",
        FieldConditionKind.SoundRecording => "field_rule.sound_required",
        FieldConditionKind.ReporterSignature => "field_rule.signature_required",
        FieldConditionKind.FinalMeasurement => "field_rule.measurement_required",
        FieldConditionKind.SolutionNote => "field_rule.solution_too_short",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of condition has no code."),
    };

    // A kind that nothing here knows is not met. A condition never counts as fulfilled by accident.
    private bool IsMet(FieldCondition condition) => condition.Kind switch
    {
        FieldConditionKind.AllowedGroups => TeamIds.Intersect(condition.TeamIds ?? []).Any()
            || DepartmentIds.Intersect(condition.DepartmentIds ?? []).Any(),
        FieldConditionKind.AuthorizedPerson => MemberId is not null && MemberId == condition.MemberId,
        FieldConditionKind.Evidence => HasEvidence,
        FieldConditionKind.SoundRecording => HasSound,
        FieldConditionKind.DocumentRead or FieldConditionKind.VideoWatched => ProofsOf(condition).Any(),
        FieldConditionKind.ReporterSignature or FieldConditionKind.LivePicture => ProofsOf(condition)
            .Any(proof => proof.FileId is not null),
        FieldConditionKind.FinalMeasurement => ProofsOf(condition)
            .Any(proof => proof.Value is not null && proof.Unit == condition.Unit),
        FieldConditionKind.SolutionNote => Solution?.Trim().Length >= condition.LeastCharacters,
        _ => false,
    };

    private IEnumerable<FieldProof> ProofsOf(FieldCondition condition) =>
        Proofs.Where(proof => proof.ConditionId == condition.Id && proof.Kind == condition.Kind);
}
