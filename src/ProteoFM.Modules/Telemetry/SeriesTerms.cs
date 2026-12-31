using ProteoFM.Modules.Assets;

namespace ProteoFM.Modules.Telemetry;

public enum SeriesStep
{
    Hour,
    Day,
}

/// <summary>One hour or one day of a series. A value that nobody knows is empty, never zero.</summary>
/// <param name="StartAt">The first moment.</param>
/// <param name="EndAt">The first moment after it. The day of a change of the clock has 23 or 25 hours.</param>
/// <param name="Use">What a counter went on, without its gaps. Empty when no part of it is known, and for a gauge.</param>
/// <param name="IsEstimated">The use of a longer time between two values was shared out evenly.</param>
/// <param name="Average">The mean of the values of a gauge.</param>
/// <param name="Lowest">The lowest value of a gauge.</param>
/// <param name="Highest">The highest value of a gauge.</param>
/// <param name="Good">How many good values count.</param>
/// <param name="Uncertain">How many uncertain values count.</param>
/// <param name="Bad">How many bad values came. They count for nothing.</param>
/// <param name="Lower">How many values of a counter lay under an earlier one. They count for nothing.</param>
/// <param name="GapSeconds">For how long no value is known.</param>
public sealed record SeriesPart(
    DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? Use, bool IsEstimated, decimal? Average, decimal? Lowest,
    decimal? Highest, long Good, long Uncertain, long Bad, long Lower, long GapSeconds);

/// <param name="ChannelId">The channel that the values come from.</param>
/// <param name="Name">What people call it.</param>
/// <param name="StartAt">From when it counts in this series.</param>
/// <param name="EndAt">Until when.</param>
public sealed record SeriesSource(Guid ChannelId, string Name, DateTimeOffset StartAt, DateTimeOffset EndAt);

/// <param name="Meter">The meter or the measurement.</param>
/// <param name="Unit">The unit of the meter, in which all values stand.</param>
/// <param name="TimeZone">The time zone of the site, in which the days begin.</param>
/// <param name="Step">How long one part is.</param>
/// <param name="Use">The known use of the whole period. Empty for a gauge, and when nothing is known.</param>
/// <param name="UseInGaps">What the counter went on during gaps. It is in no part, because nobody knows when it was.</param>
/// <param name="GapSeconds">For how long no value is known.</param>
/// <param name="IsComplete">False when the period has a gap, a channel was off or nothing is known, so the use is not all of it.</param>
/// <param name="Sources">The channels of the values, one after the other.</param>
/// <param name="Parts">The hours or the days.</param>
public sealed record Series(
    ChannelMeter Meter, string Unit, string TimeZone, SeriesStep Step, decimal? Use, decimal UseInGaps, long GapSeconds,
    bool IsComplete, IReadOnlyList<SeriesSource> Sources, IReadOnlyList<SeriesPart> Parts);

/// <param name="Id">The site.</param>
/// <param name="Name">Its name.</param>
/// <param name="TimeZone">Its time zone, in which the days begin.</param>
/// <param name="Use">The known use of the meters that no other meter counts too. Empty when nothing is known.</param>
/// <param name="UseInGaps">What these meters went on during gaps.</param>
/// <param name="GapSeconds">The longest time for which one of them has no value.</param>
/// <param name="IsComplete">False when one of them has a gap, was off or knows nothing.</param>
public sealed record EnergyOfFacility(
    Guid Id, string Name, string TimeZone, decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete);

/// <param name="FacilityId">The site where the asset stands now.</param>
/// <param name="Asset">The asset.</param>
/// <param name="IsSubmeter">Another meter counts this use too, so the sum of the site leaves it out.</param>
/// <param name="Use">The known use. Empty when nothing is known.</param>
/// <param name="UseInGaps">What its meters went on during gaps.</param>
/// <param name="GapSeconds">The longest time for which one of them has no value.</param>
/// <param name="IsComplete">False when one of them has a gap or knows nothing.</param>
public sealed record EnergyOfAsset(
    Guid FacilityId, AssetReference Asset, bool IsSubmeter, decimal? Use, decimal UseInGaps, long GapSeconds,
    bool IsComplete);

/// <param name="From">The first day.</param>
/// <param name="To">The last day, which still belongs to the period.</param>
/// <param name="Unit">Always kWh.</param>
/// <param name="Facilities">The sites with an energy meter that has a channel.</param>
/// <param name="Assets">Their assets.</param>
public sealed record EnergyReport(
    DateOnly From, DateOnly To, string Unit, IReadOnlyList<EnergyOfFacility> Facilities,
    IReadOnlyList<EnergyOfAsset> Assets);

/// <summary>What a submeter of an asset counted in the last 7 days, until now.</summary>
/// <param name="Id">The meter.</param>
/// <param name="Name">Its name.</param>
/// <param name="Unit">The unit of the use.</param>
/// <param name="Use">What it went on, without its gaps. Empty when nothing is known, never zero for that.</param>
/// <param name="UseInGaps">What it went on during gaps.</param>
/// <param name="GapSeconds">For how long there were no values.</param>
/// <param name="IsComplete">Something is known, and there is no gap.</param>
public sealed record SubmeterUse(
    Guid Id, string Name, string Unit, decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete);
