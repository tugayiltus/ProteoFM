import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { VStack } from '@astryxdesign/core/Stack';
import { pixel, proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { assetAddress } from '../assets/assets';
import { MoveDialog } from './MoveDialog';
import { Maintainer, PeriodState } from './labels';
import { canMove, periodAddress, type Period } from './maintenance';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
const MENU_WIDTH = 72;

/** Periods as rows. Each one that is not over can be moved from here. */
export function PeriodTable({ periods }: { periods: Period[] }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const [moved, setMoved] = useState<Period | null>(null);
  return (
    <>
      <RecordTable<Period & { key: string } & Record<string, unknown>>
        aria-label={t('maintenance.periods')}
        idKey="key"
        data={periods.map((period) => ({ ...period, key: `${period.planId} ${period.periodOn}` }))}
        columns={[
          {
            key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: (period) => <Link href={periodAddress(period)}>{dateTimeIn(period.timeZone, period.dueAt)}</Link>,
          },
          {
            key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
            renderCell: ({ title, asset }) => (
              <VStack gap={0}>
                <Text>{title}</Text>
                <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>
              </VStack>
            ),
          },
          {
            key: 'status', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: (period) => <PeriodState period={period} />,
          },
          {
            key: 'maintainer', header: t('maintenance.maintainer'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ maintainer }) => <Maintainer of={maintainer} />,
          },
          {
            key: 'actions', header: t('members.actions'), width: pixel(MENU_WIDTH),
            renderCell: (period) => period.status && canMove(period.status) && (
              <MoreMenu
                label={t('people.actionsFor', { name: `${period.title}, ${dateTimeIn(period.timeZone, period.dueAt)}` })}
                items={[{ label: t('maintenance.move'), onClick: () => setMoved(period) }]}
              />
            ),
          },
        ]}
      />
      {moved && <MoveDialog key={periodAddress(moved)} period={moved} onClose={() => setMoved(null)} />}
    </>
  );
}
