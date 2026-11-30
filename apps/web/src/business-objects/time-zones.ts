/** Time zones offered when setting up a business. The API validates the identifier. */
export const defaultTimeZone = "America/Chicago";

export const timeZones: { id: string; label: string }[] = [
  { id: "America/New_York", label: "Eastern time (New York)" },
  { id: "America/Chicago", label: "Central time (Chicago)" },
  { id: "America/Denver", label: "Mountain time (Denver)" },
  { id: "America/Phoenix", label: "Mountain time, no daylight saving (Phoenix)" },
  { id: "America/Los_Angeles", label: "Pacific time (Los Angeles)" },
  { id: "America/Anchorage", label: "Alaska time (Anchorage)" },
  { id: "Pacific/Honolulu", label: "Hawaii time (Honolulu)" },
];

/** The list to show in a form, keeping a saved zone that is not one of the usual choices. */
export function timeZoneOptions(current?: string | null): { value: string; label: string }[] {
  const options = timeZones.map((zone) => ({ value: zone.id, label: zone.label }));
  if (current && !timeZones.some((zone) => zone.id === current)) options.push({ value: current, label: current });
  return options;
}
