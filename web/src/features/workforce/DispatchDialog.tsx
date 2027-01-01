import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { problemText } from '../../shell/problemText';
import { useDates } from '../../shell/useDates';
import { useMeasures } from '../fieldService/useMeasures';
import type { BulkOutcome } from '../workOrders/BulkOutcome';
import { LoadChange } from './LoadChange';
import { useDispatchPlan, type DispatchPlan } from './schedule';
import { useScheduleChanges } from './useScheduleChanges';
import { useRefreshWorkforce } from './workforce';

export type Outcome = Parameters<typeof BulkOutcome>[0]['outcome'];
type Proposal = DispatchPlan['items'][number];

/** What the assistant proposes for one piece of work, or why it proposes nobody. */
function Reasons({ proposal: { refusal, person, startsAt, minutes, bookedMinutes, before, after, skills }, timeZone }: {
  proposal: Proposal; timeZone: string;
}) {
  const { t } = useTranslation();
  const { workTime } = useMeasures();
  const { dateTimeIn } = useDates();
  if (refusal) {
    return <Text weight="semibold">{problemText(t, refusal)}</Text>;
  }

  return (
    <VStack gap={0}>
      <Text weight="semibold">{person?.name}</Text>
      {startsAt && minutes !== null && <Text>{t('schedule.startLength', { time: dateTimeIn(timeZone, startsAt), length: workTime(minutes) })}</Text>}
      {skills.length > 0 && <Text>{t('schedule.skillsFit', { skills: skills.join(', ') })}</Text>}
      <Text>{t('schedule.nextTwoWeeks', { time: workTime(bookedMinutes) })}</Text>
      {before && <LoadChange before={before} after={after} />}
    </VStack>
  );
}

/** Shows all proposals before any of them counts. Each piece of work is decided for itself. */
export function DispatchDialog({ site, workOrderIds, onDone, onClose }: {
  site: string; workOrderIds: string[]; onDone: (outcome: Outcome) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { dispatch } = useScheduleChanges();
  const refresh = useRefreshWorkforce();
  const { data: plan, error } = useDispatchPlan(site, workOrderIds);
  const [left, setLeft] = useState<readonly string[]>([]);
  const chosen = (plan?.items ?? []).flatMap(({ refusal, workOrderId, version, person, startsAt, minutes }) => (
    !refusal && person && startsAt && !left.includes(workOrderId) ? [{ id: workOrderId, version, membershipId: person.id, startsAt, minutes }] : []
  ));
  const assign = useMutation({
    mutationFn: async ({ items, policyVersion }: DispatchPlan) => {
      const results = await dispatch({ facilityId: site, policyVersion, items: chosen }) ?? [];
      const titles = new Map(items.map(({ workOrderId, number, title }) => [workOrderId, `${number} ${title}`]));
      onDone({
        done: results.filter(({ isDone }) => isDone).length,
        refused: results.filter(({ isDone }) => !isDone).map(({ id, code }) => ({ id, title: titles.get(id) ?? '', code: code ?? '' })),
      });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('schedule.proposals')}
      error={assign.error}
      isUnsaved={false}
      isSaving={assign.isPending}
      saveLabel={t('schedule.assign', { count: chosen.length })}
      onSave={plan && chosen.length > 0 ? () => assign.mutate(plan) : undefined}
      onReload={() => void refresh()}
      isKept
      onClose={onClose}
    >
      <Unconfirmed error={assign.error} />
      <ProblemBanner error={error} />
      {!plan && !error && <Spinner label={t('schedule.searching')} />}
      {plan && chosen.length === 0 && left.length === 0 && <Banner role="alert" status="warning" container="card" title={t('schedule.noProposal')} />}
      {plan && (
        <>
          <Text color="secondary">{t('schedule.proposalsHelp')}</Text>
          <List aria-label={t('schedule.proposals')} hasDividers>
            {plan.items.map((proposal) => {
              const { workOrderId, number, title, refusal } = proposal;
              return (
                <ListItem
                  key={workOrderId}
                  label={refusal ? `${number} ${title}` : (
                    <CheckboxInput
                      label={`${number} ${title}`}
                      value={!left.includes(workOrderId)}
                      isDisabled={assign.isPending}
                      onChange={(isChosen) => setLeft(isChosen ? left.filter((id) => id !== workOrderId) : [...left, workOrderId])}
                    />
                  )}
                  description={<Reasons proposal={proposal} timeZone={plan.timeZone} />}
                />
              );
            })}
          </List>
        </>
      )}
    </EditDialog>
  );
}
