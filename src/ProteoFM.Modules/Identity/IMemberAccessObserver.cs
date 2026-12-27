namespace ProteoFM.Modules.Identity;

/// <summary>Learns inside the same transaction that the roles of a member changed or that the access was closed.</summary>
public interface IMemberAccessObserver
{
    /// <param name="userId">The person.</param>
    /// <param name="grants">What the person may do from now on. Empty when the access is closed.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    Task AccessChangedAsync(Guid userId, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken);
}

/// <summary>Tells everybody who has to know that the roles of a member changed or that the access was closed.</summary>
public sealed class MemberAccessNotice(IEnumerable<IMemberAccessObserver> observers)
{
    /// <summary>The caller saves. What an observer changes belongs to the same transaction.</summary>
    internal async Task AccessChangedAsync(
        Guid userId, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        foreach (var observer in observers)
        {
            await observer.AccessChangedAsync(userId, grants, cancellationToken);
        }
    }
}
