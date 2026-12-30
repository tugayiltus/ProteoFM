import type { components } from '../../api/schema';
import type { Field } from '../procedures/definition';

interface Need {
  serial: string;
  needsService: boolean;
}

/** What was entered for each question. */
export type Needs = Record<string, Need>;

export const NO_NEED: Need = { serial: '', needsService: false };

/** Only what was filled in, and only for the questions that are still outside the range. */
export const filledNeeds = (fields: Field[], needs: Needs): components['schemas']['FollowUpNeed'][] => fields.flatMap(({ id }) => {
  const { serial, needsService } = needs[id] ?? NO_NEED;
  const number = serial.trim();
  return number || needsService ? [{ fieldId: id, serial: number || null, needsService }] : [];
});
