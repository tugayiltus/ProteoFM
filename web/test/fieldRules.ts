import type { components } from '../src/api/schema';
import { problem, type Handler } from './fakeApi';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { WATER } from './workCatalog';

type FieldCondition = components['schemas']['FieldCondition'];
type FieldRuleFault = components['schemas']['FieldRuleFault'];
type FieldRuleItem = components['schemas']['FieldRuleItem'];
type FieldRuleConflictItem = components['schemas']['FieldRuleConflictItem'];
type FieldConditionItem = components['schemas']['FieldConditionItem'];
type PlaceItem = NonNullable<FieldConditionItem['place']>;
type CreationCondition = components['schemas']['CreationCondition'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

/** Only one team may start, and only at the site. */
export const ONE_TEAM: FieldCondition = { id: id('f301'), stage: 'Start', kind: 'AllowedGroups', teamIds: [NIGHT.id], departmentIds: [] };
export const AT_SITE: FieldCondition = { id: id('f302'), stage: 'Start', kind: 'Place', target: 'Facility', radiusMeters: 300, keepDays: 30 };
export const CAMERA_PICTURE: FieldCondition = { id: id('f303'), stage: 'HandIn', kind: 'LivePicture' };
export const RULES: readonly FieldCondition[] = [ONE_TEAM, AT_SITE, CAMERA_PICTURE];

export const CATEGORY_FAULT: FieldRuleFault = {
  kind: 'CategoryConflict', conditionId: CAMERA_PICTURE.id, field: null, categoryId: WATER.id, categoryName: WATER.name,
};

/** Published rules that a later change of a category made wrong. */
export const conflictOf = (type: { id: string; key: string | null; name: string | null }): FieldRuleConflictItem => ({
  workTypeId: type.id, workTypeKey: type.key, workTypeName: type.name, number: 1, faults: [CATEGORY_FAULT],
});

/** The rules of a type with their draft and versions, as the server keeps them. The first version is published. */
export function rulesAnswers(typeId: string, faults: readonly FieldRuleFault[] = []): Record<string, Handler> {
  const path = `/orgs/${NORTH.id}/work-types/${typeId}/field-rules`;
  const versions: FieldCondition[][] = [[...RULES]];
  let draft: FieldCondition[] = [...RULES];
  let version = 1;
  const read = (): FieldRuleItem => ({
    workTypeId: typeId, version, conditions: draft, publishedNumber: versions.length,
    faults: faults.filter(({ conditionId }) => draft.some((condition) => condition.id === conditionId)),
  });
  const at = (number: number) => ({ number, publishedAt: '2026-12-24T09:00:00Z', publishedByName: 'Bora Kaya' });
  const readVersion: Handler = (_, address) => {
    const number = Number(address.split('/').at(-1));
    return { ...at(number), conditions: versions[number - 1] };
  };
  return {
    [`GET ${path}`]: read,
    [`GET ${path}/versions`]: () => ({ items: versions.map((_, index) => at(index + 1)).reverse(), total: versions.length }),
    [`GET ${path}/versions/1`]: readVersion,
    [`GET ${path}/versions/2`]: readVersion,
    [`PUT ${path}/draft`]: (body) => {
      const sent = body as { version: number; conditions: FieldCondition[] };
      if (sent.version !== version) {
        return problem(409, 'version.conflict');
      }

      draft = sent.conditions;
      version += 1;
      return read();
    },
    [`POST ${path}/publish`]: () => {
      versions.push(draft);
      return read();
    },
  };
}

/** A condition of one work order that nobody has met yet. */
export const openCondition = (last: string, more: Pick<FieldConditionItem, 'stage' | 'kind'> & Partial<FieldConditionItem>): FieldConditionItem => ({
  id: id(last), subject: null, target: null, radiusMeters: null, quantity: null, unit: null, least: null, most: null, leastCharacters: null,
  isMet: false, refusal: null, source: null, place: null, isReleased: false, releaseReason: null, ...more,
});

export const NEAR_SITE = openCondition('f401', {
  stage: 'Step', kind: 'Place', target: 'Facility', radiusMeters: 300, refusal: 'field_rule.place_required',
});
export const LIVE_PICTURE = openCondition('f402', { stage: 'HandIn', kind: 'LivePicture', refusal: 'field_rule.live_picture_required' });
export const READ_PLAN = openCondition('f403', {
  stage: 'Step', kind: 'DocumentRead', subject: 'Escape plan', refusal: 'field_rule.document_required',
});
export const WATCH_VIDEO = openCondition('f404', {
  stage: 'Step', kind: 'VideoWatched', subject: 'Ladder safety', refusal: 'field_rule.video_required',
});
export const HEAR_PUMP = openCondition('f405', { stage: 'HandIn', kind: 'SoundRecording', refusal: 'field_rule.sound_required' });
export const SIGN = openCondition('f406', { stage: 'HandIn', kind: 'ReporterSignature', refusal: 'field_rule.signature_required' });
export const PRESSURE = openCondition('f407', {
  stage: 'HandIn', kind: 'FinalMeasurement', quantity: 'Pressure', unit: 'Bar', least: 1, most: 6, refusal: 'field_rule.measurement_required',
});
export const LONG_NOTE = openCondition('f408', {
  stage: 'HandIn', kind: 'SolutionNote', leastCharacters: 40, refusal: 'field_rule.solution_too_short',
});

const REFUSALS = { Inside: null, Outside: 'field_rule.place_outside', Uncertain: 'field_rule.place_uncertain' } as const;

/** The place condition after a measurement, as the server decided about it. */
export const placed = (outcome: PlaceItem['outcome'], distanceMeters: number, accuracyMeters: number): FieldConditionItem => ({
  ...NEAR_SITE,
  isMet: outcome === 'Inside',
  refusal: REFUSALS[outcome],
  place: {
    id: id('f4a1'), outcome, checkedAt: '2026-12-24T11:00:01Z', isAccepted: null, distanceMeters, accuracyMeters, measuredAt: '2026-12-24T11:00:00Z',
  },
});

/** Keeps the proofs of one work order like the server. The place is as the test says, because the server decides about it. */
export function conditionAnswers(work: string, conditions: readonly FieldConditionItem[], measured: FieldConditionItem = NEAR_SITE): Record<string, Handler> {
  let now = [...conditions];
  const put = (next: FieldConditionItem) => {
    now = now.map((one) => (one.id === next.id ? next : one));
    return now;
  };
  const answers: Record<string, Handler> = { [`GET ${work}/field-conditions`]: () => now };
  for (const condition of conditions) {
    const path = `${work}/field-conditions/${condition.id}`;
    const met: FieldConditionItem = { ...condition, isMet: true, refusal: null };
    answers[`POST ${path}/position`] = () => put(measured);
    answers[`POST ${path}/proof`] = (body) => {
      const { origin, unit } = body as components['schemas']['NewFieldProof'];
      if (condition.kind === 'LivePicture' && origin !== 'Camera') {
        return problem(422, 'field_rule.live_picture_required');
      }

      if (condition.unit !== null && unit !== condition.unit) {
        return problem(422, 'field_rule.unit_not_confirmed');
      }

      return put(condition.kind === 'LivePicture' ? { ...met, source: 'NotProven' } : met);
    };
  }

  return answers;
}

/** New work asks for a declaration and for the place. */
export const CREATE_READ: CreationCondition = { id: id('f501'), kind: 'DocumentRead', subject: 'House rules', target: null, radiusMeters: null };
export const CREATE_NEAR: CreationCondition = { id: id('f502'), kind: 'Place', subject: null, target: 'Facility', radiusMeters: 300 };

/** What a device tells about its place. */
export const DEVICE_PLACE = { latitude: 41.0082, longitude: 28.9784, accuracy: 20 };
