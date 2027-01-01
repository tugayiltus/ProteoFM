import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Switch } from '@astryxdesign/core/Switch';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { notificationAddress, useMarkRead, useNotifications, type NotificationItem } from './notifications';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 200;
const CELL_WIDTH = 140;
const STATE_WIDTH = 190;

/** What the signed-in person was told, the newest first. */
export default function NotificationsPage() {
  const { t } = useTranslation();
  const { dateTime, day } = useDates();
  const { page, text, change } = useAddressFilter();
  const isUnreadOnly = text('unread') === 'true';
  const { data, error } = useNotifications(page, isUnreadOnly);
  const mark = useMarkRead();
  // Only a list that fits on one page tells that nothing is unread.
  const isAllRead = data !== undefined && data.total <= data.items.length && data.items.every(({ readAt }) => readAt);
  return (
    <Page
      title={t('notifications.title')}
      actions={<Button label={t('notifications.readAll')} onClick={() => mark.mutate(null)} isDisabled={mark.isPending || isAllRead} />}
    >
      <ProblemBanner error={error ?? mark.error} />
      {mark.isSuccess && mark.variables === null && <Done text={t('notifications.allRead')} />}
      <Switch label={t('notifications.unreadOnly')} value={isUnreadOnly} onChange={(value) => change('unread', value ? 'true' : null)} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t(isUnreadOnly ? 'notifications.noneUnread' : 'notifications.none')} />}
      {data && data.items.length > 0 && (
        <RecordTable<NotificationItem & Record<string, unknown>>
          aria-label={t('notifications.title')}
          idKey="id"
          data={data.items}
          columns={[
            {
              key: 'kind', header: t('notifications.what'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ kind, actorName }) => (
                <VStack gap={0}>
                  <Text>{t(`notifications.kind.${kind}`)}</Text>
                  {actorName && <Text type="supporting" color="secondary">{actorName}</Text>}
                </VStack>
              ),
            },
            {
              key: 'title', header: t('notifications.work'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => {
                const address = notificationAddress(item);
                // A leave has neither a title nor a number. Its days and its person say which one it is.
                const [title, below] = item.leave
                  ? [t('workforce.fromTo', { from: day(item.leave.firstDay), to: day(item.leave.lastDay) }), item.leave.name]
                  : [item.title, item.number];
                // A message and an incident name nothing of what they are about, so the link says only what it opens, and its time tells it apart.
                const what = t(item.incidentId ? 'incidents.one' : 'messages.open');
                return address ? (
                  <VStack gap={0}>
                    <Link
                      href={address}
                      onClick={() => !item.readAt && mark.mutate(item.id)}
                      {...(!title && { 'aria-label': t('notifications.linkAt', { what, time: dateTime(item.createdAt) }) })}
                    >
                      {title ?? what}
                    </Link>
                    <Text type="supporting" color="secondary">{below}</Text>
                  </VStack>
                ) : <Text color={item.title ? 'primary' : 'secondary'}>{item.title ?? t('notifications.hidden')}</Text>;
              },
            },
            {
              key: 'createdAt', header: t('notifications.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
            {
              key: 'actions', header: t('notifications.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: ({ id, readAt }) => (readAt
                ? <Text color="secondary">{t('notifications.read')}</Text>
                : (
                  <VStack gap={1}>
                    <Badge variant="info" label={t('notifications.unread')} />
                    <HStack><Button size="sm" label={t('notifications.markRead')} onClick={() => mark.mutate(id)} isDisabled={mark.isPending} /></HStack>
                  </VStack>
                )),
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </Page>
  );
}
