import type { OpenBooking } from './booking';
import type { PoolItem } from './schedule';

/** What somebody holds with the mouse. */
export type Held = { item: PoolItem } | { booking: OpenBooking; membershipId: string };
/** Where they let it go. A month has no columns for people, and only hours have an instant. */
export interface Place { day: string; membershipId?: string; instant?: string }

export interface ScheduleActions {
  change: (what: 'move' | 'handover' | 'release', booking: OpenBooking, membershipId: string) => void;
  hold: (held: Held | null) => void;
  drop: (place: Place) => void;
}
