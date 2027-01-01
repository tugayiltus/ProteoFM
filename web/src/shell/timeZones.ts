/**
 * The names of the time zones to choose from. The list of the browser lacks UTC and may lack an older name that is already saved,
 * so a field would show such a value as empty.
 */
export const timeZonesWith = (saved?: string | null): string[] => [...new Set([...(saved ? [saved] : []), 'UTC', ...Intl.supportedValuesOf('timeZone')])];
