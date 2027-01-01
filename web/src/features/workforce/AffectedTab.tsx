import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { problemText } from '../../shell/problemText';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { AssignAgain, AssignAgainDialog, type PlannedPiece } from './AssignAgain';
import { useAffectedWork, type AffectedWork, type PlannedSite } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;

type Row = AffectedWork & Record<string, unknown>;

/** The booking of a row. The server gives all of its values or none. */
const bookingOf = ({ bookingId, bookingVersion, startsAt, endsAt }: AffectedWork) => (
  bookingId !== null && bookingVersion !== null && startsAt !== null && endsAt !== null
    ? { id: bookingId, version: bookingVersion, startsAt, endsAt }
    : null
);

/** Work whose person cannot do it any more as it is planned. Nothing changes hands by itself: a planner assigns it again. */
export function AffectedTab({ site, address }: { site: PlannedSite & { timeZone: string }; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = useAffectedWork(site.id, address.page);
  const [done, setDone] = useState<string | null>(null);
  const [open, setOpen] = useState<PlannedPiece | null>(null);
  // Work that fits again leaves the list, and its button with it.
  useFocusAfter(open !== null);
  return (
    <VStack gap={4}>
      <Text color="secondary">{t('workforce.affectedHelp')}</Text>
      {done && <Done text={done} />}
      <ListFrame address={address} none={t('workforce.noAffected')} error={error} data={data}>
        <RecordTable<Row>
          aria-label={t('workforce.affected')}
          data={(data?.items ?? []).map((item) => ({ ...item, id: item.work.id }))}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'work', header: t('schedule.work'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ work }) => (
                <VStack gap={0}>
                  <Link href={`/work-orders/${work.id}`}>{work.title}</Link>
                  <Text type="supporting" color="secondary">{work.number}</Text>
                </VStack>
              ),
            },
            {
              key: 'assigneeName', header: t('members.person'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ assigneeName }) => <Text>{assigneeName}</Text>,
            },
            {
              key: 'reason', header: t('workforce.reason'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ reason }) => <Text>{problemText(t, reason)}</Text>,
            },
            {
              key: 'startsAt', header: t('schedule.time'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ startsAt, endsAt, dueAt }) => (
                <VStack gap={0}>
                  <Text>
                    {startsAt && endsAt
                      ? t('workforce.fromTo', { from: dateTimeIn(site.timeZone, startsAt), to: dateTimeIn(site.timeZone, endsAt) })
                      : t('schedule.kinds.Unscheduled')}
                  </Text>
                  {dueAt && <Text type="supporting" color="secondary">{t('schedule.due', { time: dateTimeIn(site.timeZone, dueAt) })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <AssignAgain piece={{ work: item.work, assigneeId: item.assigneeId, booking: bookingOf(item) }} onOpen={setOpen} />,
            },
          ]}
        />
      </ListFrame>
      {open && <AssignAgainDialog piece={open} onDone={setDone} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
