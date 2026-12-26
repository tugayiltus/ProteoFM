namespace ProteoFM.Modules.Platform;

/// <summary>A record whose time has come.</summary>
internal sealed record DueRecord(Guid TenantId, Guid Id);

/// <summary>Goes through the records of one kind whose time has come, the oldest first.</summary>
internal static class DueRecords
{
    public const int BatchSize = 100;

    /// <summary>
    /// Records that fail, or that another worker holds, stay due. Each one is read once in a run, so that they do not
    /// hold up the later ones. After a full batch of changes the other kinds get their turn.
    /// </summary>
    /// <param name="find">Reads the next batch without the records of the list.</param>
    /// <param name="handle">Returns false when another worker or a person was faster.</param>
    /// <param name="logFailure">Gets the error too. Its message can hold personal data.</param>
    /// <param name="cancellationToken">Ends the run.</param>
    /// <returns>The number of records that this run changed.</returns>
    public static async Task<int> HandleAsync(
        Func<List<Guid>, CancellationToken, Task<List<DueRecord>>> find,
        Func<DueRecord, CancellationToken, Task<bool>> handle,
        Action<DueRecord, Exception> logFailure,
        CancellationToken cancellationToken)
    {
        var count = 0;
        var passed = new List<Guid>();
        List<DueRecord> rows;
        do
        {
            rows = await find(passed, cancellationToken);
            foreach (var due in rows)
            {
                var isChanged = false;
                try
                {
                    isChanged = await handle(due, cancellationToken);
                }
                catch (Exception error) when (!cancellationToken.IsCancellationRequested)
                {
                    // The others do not wait for it. The next run tries it again.
                    logFailure(due, error);
                }

                if (isChanged)
                {
                    count++;
                }
                else
                {
                    passed.Add(due.Id);
                }
            }
        }
        while (rows.Count == BatchSize && count < BatchSize);

        return count;
    }
}
