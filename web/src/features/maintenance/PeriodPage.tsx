import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import type { components } from '../../api/schema';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { assetAddress } from '../assets/assets';
import { workOrderAddress } from '../workOrders/workOrders';
import { MoveDialog } from './MoveDialog';
import { Maintainer, PeriodState } from './labels';
import { CALENDAR_ADDRESS, canMove, planAddress, usePeriod, type Period } from './maintenance';

type Move = components['schemas']['MaintenanceMoveItem'];

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;

function Moves({ moves, timeZone }: { moves: Move[]; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('maintenance.moves')}</Heading>
      {moves.length === 0 && <Text>{t('maintenance.noMoves')}</Text>}
      {moves.length > 0 && (
        <RecordTable<Move & Record<string, unknown>>
          aria-label={t('maintenance.moves')}
          idKey="movedAt"
          data={moves}
          columns={[
            {
              key: 'fromDueAt', header: t('maintenance.before'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ fromDueAt }) => <Text>{dateTimeIn(timeZone, fromDueAt)}</Text>,
            },
            {
              key: 'toDueAt', header: t('maintenance.after'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ toDueAt }) => <Text>{dateTimeIn(timeZone, toDueAt)}</Text>,
            },
            { key: 'reason', header: t('approvals.reason'), width: proportional(2, { minWidth: CELL_WIDTH }) },
            {
              key: 'movedBy', header: t('members.person'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ movedBy }) => <Text>{movedBy ?? '–'}</Text>,
            },
            {
              key: 'movedAt', header: t('assets.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ movedAt }) => <Text>{dateTime(movedAt)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

function Details({ period }: { period: Period }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { planId, asset, category, firstDueAt, dueAt, endsAt, timeZone, maintainer, workOrderId, workOrderNumber, title } = period;
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      <MetadataListItem label={t('locations.state')}><PeriodState period={period} /></MetadataListItem>
      <MetadataListItem label={t('workOrders.due')}>{dateTimeIn(timeZone, dueAt)}</MetadataListItem>
      <MetadataListItem label={t('maintenance.first')}>{dateTimeIn(timeZone, firstDueAt)}</MetadataListItem>
      <MetadataListItem label={t('maintenance.end')}>{dateTimeIn(timeZone, endsAt)}</MetadataListItem>
      <MetadataListItem label={t('requests.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
      <MetadataListItem label={t('maintenance.plan')}><Link href={planAddress(planId)}>{title}</Link></MetadataListItem>
      <MetadataListItem label={t('categories.category')}>{category.name}</MetadataListItem>
      <MetadataListItem label={t('maintenance.maintainer')}><Maintainer of={maintainer} /></MetadataListItem>
      <MetadataListItem label={t('maintenance.work')}>
        {workOrderId ? <Link href={workOrderAddress(workOrderId)}>{workOrderNumber ?? title}</Link> : t('maintenance.noWork')}
      </MetadataListItem>
    </MetadataList>
  );
}

/** One period of a plan: when it was due at first, when it is due now, and who moved it why. */
export default function PeriodPage() {
  const { t } = useTranslation();
  const { id = '', day: periodOn = '' } = useParams();
  const { day } = useDates();
  const { data, error } = usePeriod(id, periodOn);
  const [isMoving, setIsMoving] = useState(false);
  const period = data?.occurrence;
  return (
    <Page
      title={period ? t('maintenance.periodOf', { name: period.title, day: day(period.periodOn) }) : t('maintenance.period')}
      actions={(
        <>
          {period?.status && canMove(period.status) && <Button label={t('maintenance.move')} variant="primary" onClick={() => setIsMoving(true)} />}
          <MoreActions
            items={[
              { label: t('maintenance.back'), href: planAddress(id) },
              { label: t('maintenance.calendar'), href: CALENDAR_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {period && <Details period={period} />}
      {data && period && <Moves moves={data.moves} timeZone={period.timeZone} />}
      {period && isMoving && <MoveDialog period={period} onClose={() => setIsMoving(false)} />}
    </Page>
  );
}
