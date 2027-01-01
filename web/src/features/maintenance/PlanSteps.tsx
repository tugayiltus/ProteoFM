import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { DatesDialog } from './DatesDialog';
import { StepButton } from './StepButton';
import { SuspendDialog } from './SuspendDialog';
import { PlanProblems } from './labels';
import { newestRevision, planAddress, useConflicts, type PlanConflict, type PlanDetails } from './maintenance';
import { usePlanChanges } from './usePlanChanges';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 160;

/** What stands in the way: which plan needs the same asset or the same people, and when. */
function Conflicts({ id, timeZone, onChoose }: { id: string; timeZone: string; onChoose: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = useConflicts(id);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('maintenance.conflicts')}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && data.length > 0 && (
        <RecordTable<PlanConflict & { key: string } & Record<string, unknown>>
          aria-label={t('maintenance.conflicts')}
          idKey="key"
          data={data.map((one, index) => ({ ...one, key: String(index) }))}
          columns={[
            {
              key: 'kind', header: t('maintenance.shared'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`maintenance.kind.${kind}`)}</Text>,
            },
            {
              key: 'dueAt', header: t('maintenance.thisPlan'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ dueAt }) => <Text>{dateTimeIn(timeZone, dueAt)}</Text>,
            },
            {
              key: 'title', header: t('maintenance.otherPlan'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ planId, title }) => (
                planId ? <Link href={planAddress(planId)}>{title}</Link> : <Text>{t('maintenance.hiddenPlan')}</Text>
              ),
            },
            {
              key: 'otherDueAt', header: t('maintenance.otherTime'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ otherDueAt, otherEndsAt }) => (
                <Text>{`${dateTimeIn(timeZone, otherDueAt)} – ${dateTimeIn(timeZone, otherEndsAt)}`}</Text>
              ),
            },
          ]}
        />
      )}
      <HStack>
        <Button label={t('maintenance.otherDate')} variant="primary" onClick={onChoose} />
      </HStack>
    </VStack>
  );
}

/** What can be done with a plan now: publish its draft, suspend it, or let it go on. */
export function PlanSteps({ plan }: { plan: PlanDetails }) {
  const { t } = useTranslation();
  const { id, version, state, draft } = plan;
  const revision = newestRevision(plan);
  const { publish, resume, refresh } = usePlanChanges(id);
  const [open, setOpen] = useState<'suspend' | 'dates' | null>(null);
  const step = useMutation({ mutationFn: (send: typeof publish) => send({ version }) });
  const close = () => setOpen(null);
  const { error } = step;
  const isRefused = error instanceof ApiError && error.code === 'maintenance.conflict';
  return (
    <VStack gap={3}>
      <ProblemBanner
        error={error}
        endContent={isConflict(error) ? <Button label={t('common.reload')} onClick={() => void refresh().then(step.reset)} /> : undefined}
      />
      <Unconfirmed error={error} />
      <PlanProblems error={error} />
      {isRefused && revision && <Conflicts id={id} timeZone={revision.terms.timeZone} onChoose={() => setOpen('dates')} />}
      {draft && (
        <Banner
          status="info"
          title={t(state === 'Draft' ? 'maintenance.waits' : 'maintenance.changeWaits')}
          endContent={(
            <StepButton
              label={t('maintenance.publish')}
              question={t(state === 'Draft' ? 'maintenance.publishQuestion' : 'maintenance.publishChangeQuestion')}
              variant="primary"
              isPending={step.isPending}
              onConfirm={(options) => step.mutate(publish, options)}
            />
          )}
        />
      )}
      {state === 'Active' && <HStack><Button label={t('maintenance.suspend')} onClick={() => setOpen('suspend')} /></HStack>}
      {state === 'Suspended' && (
        <HStack>
          <StepButton
            label={t('maintenance.resume')}
            question={t('maintenance.resumeQuestion')}
            isPending={step.isPending}
            onConfirm={(options) => step.mutate(resume, options)}
          />
        </HStack>
      )}
      {open === 'suspend' && <SuspendDialog id={id} title={revision?.terms.title ?? plan.asset.name} version={version} onClose={close} />}
      {open === 'dates' && revision && (
        <DatesDialog
          id={id}
          version={version}
          revision={revision}
          onClose={() => {
            // The refusal was about the dates before.
            step.reset();
            close();
          }}
        />
      )}
    </VStack>
  );
}
