import type { OpenBooking, Target } from './booking';
import type { PoolItem } from './schedule';

/** What somebody holds with the mouse. */
export type Held = { item: PoolItem } | { booking: OpenBooking; membershipId: string };
/** Where they let it go. A month has no columns for people, and only hours have a time. */
export type Place = { day: string } & Partial<Target>;

export interface ScheduleActions {
  change: (what: 'move' | 'handover' | 'release', booking: OpenBooking, membershipId: string) => void;
  hold: (held: Held | null) => void;
  drop: (place: Place) => void;
}
