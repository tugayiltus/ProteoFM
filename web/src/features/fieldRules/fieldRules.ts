import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { useRefreshRequestCategories } from '../workCatalog/workCatalog';

export type FieldRuleItem = components['schemas']['FieldRuleItem'];
export type FieldCondition = components['schemas']['FieldCondition'];
export type FieldRuleFault = components['schemas']['FieldRuleFault'];
export type FieldStage = components['schemas']['FieldStage'];
export type FieldConditionKind = components['schemas']['FieldConditionKind'];
export type PlaceTarget = NonNullable<components['schemas']['PlaceTarget']>;
export type MeasuredQuantity = NonNullable<components['schemas']['MeasuredQuantity']>;
export type MeasuredUnit = NonNullable<components['schemas']['MeasuredUnit']>;

/** In the order in which work meets them. */
export const STAGES = ['Create', 'Start', 'Step', 'HandIn'] as const satisfies readonly FieldStage[];
const ANYWHERE = ['AllowedGroups', 'AuthorizedPerson', 'Place', 'DocumentRead', 'VideoWatched'] as const satisfies readonly FieldConditionKind[];
const WITH_FILES = [...ANYWHERE, 'LivePicture', 'Evidence', 'SoundRecording'] as const satisfies readonly FieldConditionKind[];
/** What can be asked for at a stage. The server refuses everything else. */
export const KINDS_AT: Record<FieldStage, readonly FieldConditionKind[]> = {
  Create: ANYWHERE,
  Start: WITH_FILES,
  Step: WITH_FILES,
  HandIn: [...WITH_FILES, 'ReporterSignature', 'FinalMeasurement', 'SolutionNote'],
};
export const TARGETS = ['Facility', 'Asset'] as const satisfies readonly PlaceTarget[];
export const QUANTITIES = ['Pressure', 'Temperature', 'Acidity'] as const satisfies readonly MeasuredQuantity[];
export const UNITS_OF: Record<MeasuredQuantity, readonly [MeasuredUnit, ...MeasuredUnit[]]> = {
  Pressure: ['Bar', 'Kilopascal', 'Megapascal', 'PoundPerSquareInch'],
  Temperature: ['Celsius', 'Fahrenheit', 'Kelvin'],
  Acidity: ['Ph'],
};

/** The limits of the server. */
export const LEAST_RADIUS = 10;
export const LARGEST_RADIUS = 100_000;
export const LONGEST_KEEP_DAYS = 365;
export const LONGEST_NOTE = 4000;
export const LONGEST_SUBJECT = 200;
export const MOST_CONDITIONS = 50;

const START_RADIUS = 100;
const START_KEEP_DAYS = 30;
const START_CHARACTERS = 20;

/** A new condition with the values that most rules need. Only the fields of its kind may be there. */
export function newCondition(stage: FieldStage, kind: FieldConditionKind): FieldCondition {
  const base = { id: crypto.randomUUID(), stage, kind };
  switch (kind) {
    case 'Place':
      return { ...base, target: 'Facility', radiusMeters: START_RADIUS, keepDays: START_KEEP_DAYS };
    case 'FinalMeasurement':
      return { ...base, quantity: 'Pressure', unit: UNITS_OF.Pressure[0] };
    case 'SolutionNote':
      return { ...base, leastCharacters: START_CHARACTERS };
    default:
      return base;
  }
}

export const rulesAddress = (typeId: string) => `/admin/work-types/${typeId}/rules`;

type Described = Partial<Pick<FieldCondition, 'subject' | 'target' | 'radiusMeters' | 'quantity' | 'unit' | 'least' | 'most' | 'leastCharacters'>>
  & Pick<FieldCondition, 'kind'>;

const writeNumber = (language: string, value: number) => new Intl.NumberFormat(language, { maximumFractionDigits: 6 }).format(value);

/** A measured value with its unit. */
export const measuredValue = (t: TFunction, language: string, value: number, unit: MeasuredUnit) => (
  `${writeNumber(language, value)} ${t(`fieldRules.unit.${unit}`)}`
);

/** What a condition asks for beyond its kind. Null when the kind says it all, or when the draft is not complete. */
export function detailOf(t: TFunction, language: string, condition: Described): string | null {
  const write = (value: number) => writeNumber(language, value);
  const { kind, subject, target, radiusMeters, quantity, unit, least, most, leastCharacters } = condition;
  if (kind === 'Place') {
    return target && radiusMeters ? t(`fieldRules.within.${target}`, { radius: write(radiusMeters) }) : null;
  }

  if (kind === 'SolutionNote') {
    return leastCharacters ? t('fieldRules.atLeastCharacters', { characters: write(leastCharacters) }) : null;
  }

  if (kind === 'FinalMeasurement' && quantity && unit) {
    const parts = [
      subject,
      t('fieldRules.measuredIn', { quantity: t(`fieldRules.quantity.${quantity}`), unit: t(`fieldRules.unit.${unit}`) }),
      typeof least === 'number' && t('fieldRules.from', { value: write(least) }),
      typeof most === 'number' && t('fieldRules.upTo', { value: write(most) }),
    ];
    return parts.filter(Boolean).join(' · ');
  }

  return subject ?? null;
}

export function useDetailOf() {
  const { t, i18n } = useTranslation();
  return (condition: Described) => detailOf(t, i18n.language, condition);
}

const root = (orgId: string, typeId: string) => ['orgs', orgId, 'field-rules', typeId] as const;

export function useFieldRules(typeId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId, typeId), 'draft'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-types/{typeId}/field-rules', { params: { path: { orgId, typeId } }, signal })),
  });
}

export function useRuleVersions(typeId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId, typeId), 'versions'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-types/{typeId}/field-rules/versions', { params: { path: { orgId, typeId }, query }, signal }))
    )),
  });
}

/** A published version. It never changes. */
export function useRuleVersion(typeId: string, number: number | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId, typeId), 'versions', number],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-types/{typeId}/field-rules/versions/{number}', {
      params: { path: { orgId, typeId, number: number ?? 0 } }, signal,
    })),
    enabled: number !== null,
  });
}

/** Saves the draft and publishes it. Both count once, however often they are sent. */
export function useChangeRules(typeId: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refreshCategories = useRefreshRequestCategories();
  const path = { orgId, typeId };
  const refresh = () => client.invalidateQueries({ queryKey: root(orgId, typeId) });
  return {
    refresh,
    save: async (version: number, conditions: FieldCondition[]) => {
      const body = { version, conditions };
      await sendOnce([orgId, typeId, 'draft', body], (headers) => unwrap(api.PUT('/api/v1/orgs/{orgId}/work-types/{typeId}/field-rules/draft', {
        params: { path }, body, headers,
      })));
      await refresh();
    },
    publish: async (version: number) => {
      const body = { version };
      await sendOnce([orgId, typeId, 'publish', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/work-types/{typeId}/field-rules/publish', {
        params: { path }, body, headers,
      })));
      // The contradictions with the categories are read again as well.
      await Promise.all([refresh(), refreshCategories()]);
    },
  };
}
