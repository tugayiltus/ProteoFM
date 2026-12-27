import { ReadingChart } from './ReadingChart';
import type { MeterLine } from './meters';

/** The course of the readings of a meter. A corrected value is not part of it. */
export function MeterChart({ name, unit, lines }: { name: string; unit: string; lines: readonly MeterLine[] }) {
  const points = lines.filter(({ correctedById }) => correctedById === null)
    // A new counter begins a line of its own, because the fall between two counters is no use.
    .map(({ id, epoch, value, observedAt }) => ({ id, line: epoch, value, observedAt, time: Date.parse(observedAt) }))
    .sort((one, other) => one.line - other.line || one.time - other.time || one.value - other.value);
  return <ReadingChart name={name} unit={unit} points={points} />;
}
