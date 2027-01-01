import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Pagination } from '@astryxdesign/core/Pagination';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, StackItem, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListSearch } from '../../shell/ListSearch';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { problemText } from '../../shell/problemText';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useMeasures } from '../fieldService/useMeasures';
import { workOrderAddress } from '../workOrders/workOrders';
import { POOL_KINDS, usePool, type PoolItem, type PoolKind, type ScheduleFilter } from './schedule';
import type { ScheduleActions } from './scheduleActions';
import { useAssignmentPolicy, WORKFORCE_ADDRESS } from './workforce';

/** The narrowest columns, in pixels. */
const WORK_WIDTH = 240;
const TEXT_WIDTH = 170;
const ACTIONS_WIDTH = 130;

type Row = PoolItem & Record<string, unknown>;

/** Open work that waits for a person or for a time. A person drags it to the board, plans it in a dialog, or asks for proposals. */
export function Pool({ filter, timeZone, workType, kind, onKind, hold, isBeside, onPlan, onPropose }: {
  filter: ScheduleFilter;
  /** The one of the site, which is what its work counts in. */
  timeZone: string;
  workType: string | null;
  kind: PoolKind;
  onKind: (kind: PoolKind) => void;
  hold: ScheduleActions['hold'];
  /** It stands in a narrow part of the page, beside the people. */
  isBeside: boolean;
  onPlan: (item: PoolItem) => void;
  onPropose: (workOrderIds: string[]) => void;
}) {
  const { t } = useTranslation();
  const { workTime } = useMeasures();
  const { dateTimeIn } = useDates();
  const [{ search, page }, setAsked] = useState({ search: '', page: 1 });
  const [chosen, setChosen] = useState<readonly string[]>([]);
  const { data, error } = usePool(filter, kind, workType, useDebounced(search), page);
  const { data: policy, error: policyError } = useAssignmentPolicy(filter.site);
  const isOff = policy?.mode === 'Off';
  const canPropose = kind === 'Unassigned' && policy !== undefined && !isOff;
  const items = data?.items ?? [];
  // Work that has left the list is not proposed, although it was chosen before.
  const asked = items.map(({ work }) => work.id).filter((id) => chosen.includes(id));
  const alone = items.filter(({ checkCode }) => checkCode !== null).length;
  const lastPage = Math.max(1, Math.ceil((data?.total ?? 0) / PAGE_SIZE));
  if (data && page > lastPage) {
    setAsked({ search, page: lastPage });
  }

  return (
    <VStack gap={4}>
      <ProblemBanner error={error ?? policyError} />
      <SegmentedControl label={t('schedule.poolKind')} value={kind} onChange={(next) => onKind(next as PoolKind)}>
        {POOL_KINDS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`schedule.kinds.${one}`)} />)}
      </SegmentedControl>
      <ListSearch label={t('schedule.searchWork')} value={search} onChange={(text) => setAsked({ search: text, page: 1 })} />
      {alone > 0 && (
        <Banner role="alert" status="warning" container="card" title={t('schedule.nobodyFits', { count: alone })} description={t('schedule.nobodyFitsHelp')} />
      )}
      {isOff && kind === 'Unassigned' && (
        <VStack gap={1}>
          <Text color="secondary">{t('schedule.helpOff')}</Text>
          <Link href={`${WORKFORCE_ADDRESS}?${new URLSearchParams({ site: filter.site, tab: 'assignment' })}`}>{t('schedule.changeHelp')}</Link>
        </VStack>
      )}
      {canPropose && (
        <HStack gap={3} vAlign="center" wrap="wrap">
          <Button label={t('schedule.propose', { count: asked.length })} isDisabled={asked.length === 0} onClick={() => onPropose(asked)} />
          {lastPage > 1 && <Text color="secondary">{t('schedule.choiceOfPage')}</Text>}
        </HStack>
      )}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={t('schedule.poolEmpty')} />}
      {items.length > 0 && (
        <RecordTable<Row>
          isFolded={isBeside}
          aria-label={t('schedule.pool')}
          data={items.map((item) => ({ ...item, id: item.work.id }))}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'work', header: t('schedule.work'), width: proportional(2, { minWidth: WORK_WIDTH }),
              renderCell: (item) => (
                <Card
                  padding={2}
                  draggable
                  onDragStart={(event) => {
                    // Firefox starts no drag without data.
                    event.dataTransfer.setData('text/plain', item.work.number);
                    hold({ item });
                  }}
                  onDragEnd={() => hold(null)}
                >
                  <HStack gap={2} vAlign="start">
                    {canPropose && (
                      <CheckboxInput
                        label={t('schedule.chooseWork', { work: item.work.title })}
                        isLabelHidden
                        value={chosen.includes(item.work.id)}
                        onChange={(isChosen) => setChosen(isChosen ? [...chosen, item.work.id] : chosen.filter((id) => id !== item.work.id))}
                      />
                    )}
                    <StackItem size="fill">
                      <VStack gap={1}>
                        <Link href={workOrderAddress(item.work.id)}>{`${item.work.number} ${item.work.title}`}</Link>
                        <Text>{t(`priority.${item.work.priority}`)}</Text>
                        {item.work.dueAt && <Text color="secondary">{t('schedule.due', { time: dateTimeIn(timeZone, item.work.dueAt) })}</Text>}
                      </VStack>
                    </StackItem>
                  </HStack>
                </Card>
              ),
            },
            {
              key: 'needs', header: t('schedule.needs'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ estimateMinutes, skills }) => (
                <VStack gap={0}>
                  <Text>{estimateMinutes === null ? t('schedule.noEstimate') : workTime(estimateMinutes)}</Text>
                  {skills.length > 0 && <Text>{skills.join(', ')}</Text>}
                </VStack>
              ),
            },
            {
              key: 'checkCode', header: t('locations.state'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ work, checkCode }) => (
                <VStack gap={0}>
                  <Text>{work.assigneeName ?? t('schedule.nobody')}</Text>
                  {checkCode && <Text weight="semibold">{problemText(t, checkCode)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => <Button label={t('schedule.plan')} aria-label={t('schedule.planWork', { work: item.work.title })} onClick={() => onPlan(item)} />,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: t('schedule.pool') })} page={page} onChange={(next) => setAsked({ search, page: next })} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
