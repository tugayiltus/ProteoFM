import type { components } from '../src/api/schema';
import { problem, type Handler } from './fakeApi';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { WATER } from './workCatalog';

type FieldCondition = components['schemas']['FieldCondition'];
type FieldRuleFault = components['schemas']['FieldRuleFault'];
type FieldRuleItem = components['schemas']['FieldRuleItem'];
type FieldRuleConflictItem = components['schemas']['FieldRuleConflictItem'];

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
