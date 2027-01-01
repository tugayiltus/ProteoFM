import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { LeaveDialog } from './LeaveDialog';
import { LeaveStatusBadge } from './LeaveStatusBadge';
import { LEAVE_STATUSES, useLeaveRequests, type LeaveItem, type PlannedSite } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;

type Row = LeaveItem & Record<string, unknown>;

/** The leave of the people of a site. A planner looks at what it touches before the decision. */
export function LeaveTab({ site, address }: { site: PlannedSite & { timeZone: string }; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const status = oneOf(LEAVE_STATUSES, address.text('status')) ?? null;
  const { data, error } = useLeaveRequests(site.id, status, address.page);
  const [open, setOpen] = useState<LeaveItem | null>(null);
  return (
    <VStack gap={4}>
      <Text color="secondary">{t('workforce.leaveHelp')}</Text>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('locations.state')}
            value={status}
            placeholder={t('members.anyState')}
            options={LEAVE_STATUSES.map((value) => ({ value, label: t(`workforce.leaveStatus.${value}`) }))}
            onChange={(next) => address.change('status', next)}
            hasClear
          />
        )}
        none={t('workforce.noLeave')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('workforce.leave')}
          data={data?.items ?? []}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'name', header: t('members.person'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name }) => <Text weight="semibold">{name}</Text>,
            },
            {
              key: 'firstDay', header: t('workforce.leaveDays'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ firstDay, lastDay }) => <Text>{t('workforce.fromTo', { from: day(firstDay), to: day(lastDay) })}</Text>,
            },
            {
              key: 'status', header: t('locations.state'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ status: state, decidedAt }) => (
                <VStack gap={0}>
                  <HStack><LeaveStatusBadge status={state} /></HStack>
                  {decidedAt && <Text type="supporting" color="secondary">{dateTime(decidedAt)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'createdAt', header: t('workforce.askedAt'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (leave) => <Button label={t('workforce.lookAtLeave', { name: leave.name })} onClick={() => setOpen(leave)}>{t('rowActions.look')}</Button>,
            },
          ]}
        />
      </ListFrame>
      {open && <LeaveDialog leave={open} timeZone={site.timeZone} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
