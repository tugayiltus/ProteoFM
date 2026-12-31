import { Badge } from '@astryxdesign/core/Badge';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { useDates } from '../../shell/useDates';
import type { RecurrenceRule } from '../workOrders/repetition';
import { fieldErrorsOf, isMoved, PERIOD_COLORS, PLAN_COLORS, type Period, type PlanItem, type PlanState } from './maintenance';

export function PlanBadge({ state }: { state: PlanState }) {
  const { t } = useTranslation();
  return <Badge variant={PLAN_COLORS[state]} label={t(`maintenance.state.${state}`)} />;
}

/** The state of a period in words, and where it was before somebody moved it. */
export function PeriodState({ period }: { period: Period }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { status, firstDueAt, timeZone, isFirstDueBroken } = period;
  return (
    <VStack gap={1}>
      <HStack gap={1} wrap="wrap">
        {status && <Badge variant={PERIOD_COLORS[status]} label={t(`maintenance.status.${status}`)} />}
        {isMoved(period) && <Badge variant="neutral" label={t('maintenance.moved')} />}
      </HStack>
      {isMoved(period) && (
        <Text type="supporting" color="secondary">{t('maintenance.movedFrom', { time: dateTimeIn(timeZone, firstDueAt) })}</Text>
      )}
      {isFirstDueBroken && <Text type="supporting" color="secondary">{t('maintenance.broken')}</Text>}
    </VStack>
  );
}

/** Everybody whom a plan names: a person, a team or a department. */
export function Maintainer({ of: { assignee, team, department } }: { of: PlanItem['maintainer'] }) {
  return <Text>{[assignee, team, department].flatMap((one) => (one ? [one.name] : [])).join(' · ')}</Text>;
}

/** The distance between two periods, such as "2 weeks". */
export function Interval({ unit, every }: Pick<RecurrenceRule, 'unit' | 'every'>) {
  const { t } = useTranslation();
  return <Text>{t(`workPage.distance${unit}`, { count: every })}</Text>;
}

/** What is wrong with single fields, where the page has no form that could show it. `shown` names those that it has. */
export function FieldProblems({ error, shown }: { error: unknown; shown?: readonly string[] }) {
  const { t } = useTranslation();
  return fieldErrorsOf(error, shown).codes.map((key) => <Text key={key}>{t(`fieldError.${key}`)}</Text>);
}

const NO_FIELDS: readonly string[] = [];

/** The same for a plan. A person, a procedure or a type of it can be gone since it was written. Only its form can name another one. */
export function PlanProblems({ error, shown = NO_FIELDS }: { error: unknown; shown?: readonly string[] }) {
  const { t } = useTranslation();
  const isProcedureGone = error instanceof ApiError && 'procedureId' in error.fields;
  const known = [...shown, 'procedureId'];
  return (
    <>
      <FieldProblems error={error} shown={known} />
      {isProcedureGone && <Text>{t('maintenance.procedureGone')}</Text>}
      {fieldErrorsOf(error, known).isStale && <Text>{t('maintenance.stale')}</Text>}
    </>
  );
}
