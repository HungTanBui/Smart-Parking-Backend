namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Serializes tests that mutate process-wide state (static caches) so they cannot race other test collections.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideStateCollection
{
    /// <summary>The collection name shared by process-wide state tests.</summary>
    public const string Name = "Process-wide state";
}
