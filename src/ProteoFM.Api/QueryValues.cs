using ProteoFM.Modules.Platform;

namespace ProteoFM.Api;

internal static class QueryValues
{
    /// <summary>The address may give a number for a name, and the framework takes every number, also an unknown one.</summary>
    public static void Check(params (string Field, Enum? Value)[] values) => RejectedException.ThrowIfAny(
        values.Where(row => row.Value is { } value && !Enum.IsDefined(value.GetType(), value))
            .ToDictionary(row => row.Field, string[] (_) => ["invalid"]));
}
