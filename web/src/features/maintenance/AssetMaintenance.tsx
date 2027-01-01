import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { metersOfAssetAddress } from '../meters/meters';
import { StepButton } from './StepButton';
import { SuspendDialog } from './SuspendDialog';
import { FieldProblems, PlanBadge } from './labels';
import { newPlanAddress, planAddress, readPlan, useAssetMaintenance, usePlan, type AssetMaintenance as Shown } from './maintenance';
import { usePlanChanges } from './usePlanChanges';

type Plan = Shown['plans'][number];

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;

function Resume({ plan }: { plan: Plan }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { resume } = usePlanChanges(plan.id);
  const step = useMutation({ mutationFn: async () => resume({ version: (await readPlan(orgId, plan.id)).version }) });
  return (
    <VStack gap={2}>
      <StepButton
        label={t('maintenance.resumeNamed', { name: plan.title })}
        actionLabel={t('maintenance.resume')}
        question={t('maintenance.resumeQuestion')}
        isPending={step.isPending}
        onConfirm={(options) => step.mutate(undefined, options)}
      />
      <ProblemBanner error={step.error} />
      <FieldProblems error={step.error} />
      <Unconfirmed error={step.error} />
    </VStack>
  );
}

/** When an asset had its last maintenance, when the next one comes, and by which plans. */
export function AssetMaintenance({ id, canPlan, isActive }: { id: string; canPlan: boolean; isActive: boolean }) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  const { data, error } = useAssetMaintenance(id);
  const [suspended, setSuspended] = useState<Plan | null>(null);
  // The dialog needs the version, which the list of the plans does not have.
  const toSuspend = usePlan(suspended?.id ?? '', suspended !== null);
  const time = (instant: string | null, timeZone?: string) => (
    instant ? (timeZone ? dateTimeIn(timeZone, instant) : dateTime(instant)) : '–'
  );
  // The header repeats the time of one plan, so it uses the clocks of that plan too.
  const last = data?.plans.find(({ lastDoneAt }) => lastDoneAt === data.lastDoneAt);
  const next = data?.plans.find(({ nextDueAt }) => nextDueAt === data.nextDueAt);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {suspended && (
        <ProblemBanner error={toSuspend.error} endContent={<Button label={t('common.close')} onClick={() => setSuspended(null)} />} />
      )}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('maintenance.last')}>{time(data.lastDoneAt, last?.timeZone)}</MetadataListItem>
            <MetadataListItem label={t('maintenance.next')}>{time(data.nextDueAt, next?.timeZone)}</MetadataListItem>
          </MetadataList>
          <Link href={metersOfAssetAddress(id)}>{t('meters.ofAsset')}</Link>
          {data.plans.length === 0 && <Text>{t('maintenance.noPlans')}</Text>}
          {data.plans.length > 0 && (
            <RecordTable<Plan & Record<string, unknown>>
              aria-label={t('maintenance.plans')}
              idKey="id"
              data={data.plans}
              columns={[
                {
                  key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: CELL_WIDTH }),
                  renderCell: ({ id: planId, title }) => (canPlan ? <Link href={planAddress(planId)}>{title}</Link> : <Text>{title}</Text>),
                },
                {
                  key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ state }) => <PlanBadge state={state} />,
                },
                {
                  key: 'lastDoneAt', header: t('maintenance.last'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ lastDoneAt, timeZone }) => <Text>{time(lastDoneAt, timeZone)}</Text>,
                },
                {
                  key: 'nextDueAt', header: t('maintenance.next'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ nextDueAt, timeZone }) => <Text>{time(nextDueAt, timeZone)}</Text>,
                },
              ]}
            />
          )}
          {canPlan && (
            <VStack gap={3}>
              {data.plans.map((plan) => (
                <HStack key={plan.id}>
                  {plan.state === 'Active' && (
                    <Button
                      label={t('maintenance.suspendNamed', { name: plan.title })}
                      isLoading={suspended?.id === plan.id && toSuspend.isLoading}
                      onClick={() => setSuspended(plan)}
                    />
                  )}
                  {plan.state === 'Suspended' && <Resume plan={plan} />}
                </HStack>
              ))}
              {isActive && <HStack><Button label={t('maintenance.new')} variant="primary" href={newPlanAddress(id)} /></HStack>}
            </VStack>
          )}
        </>
      )}
      {suspended && toSuspend.data && (
        <SuspendDialog id={suspended.id} title={suspended.title} version={toSuspend.data.version} onClose={() => setSuspended(null)} />
      )}
    </VStack>
  );
}
