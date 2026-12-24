namespace ProteoFM.Worker;

internal sealed class WorkerOptions
{
    public const string Section = "Worker";

    /// <summary>
    /// A file whose time changes after every successful look at the outbox. The worker has no network port, so an
    /// old file is how the outside notices that it is stuck. Without a path, no file is written.
    /// </summary>
    public string? HeartbeatPath { get; set; }
}
