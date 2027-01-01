import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { CalendarDialog } from './CalendarDialog';
import { useCalendars, useRefreshCalendars, WEEKDAYS, weekdayName, writeHours, type CalendarItem } from './calendars';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const HOURS_WIDTH = 260;
const ACTIONS_WIDTH = 90;

type Row = CalendarItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'publish' | 'delete'; item: CalendarItem } | null;

/** The hours in which the organization works. Targets count only this time. */
export default function CalendarsPage() {
  const { t, i18n } = useTranslation();
  const dates = useDates();
  const orgId = useSignedIn().organization.id;
  const { data, error } = useCalendars();
  const refresh = useRefreshCalendars();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const onSettled = () => {
    close();
    return refresh();
  };
  const publish = useMutation({
    mutationFn: ({ id, version }: CalendarItem) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/sla/calendars/{id}/publish', { params: { path: { orgId, id } }, body: { version } }))
    ),
    onSettled,
  });
  const remove = useMutation({
    mutationFn: ({ id, version }: CalendarItem) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/sla/calendars/{id}', { params: { path: { orgId, id }, query: { version } } }))
    ),
    onSettled,
  });
  /** A new action takes the message of the last one away. */
  const show = (next: Open) => {
    publish.reset();
    remove.reset();
    setOpen(next);
  };
  const actionsOf = (item: CalendarItem) => {
    const edit = () => show({ what: 'edit', item });
    if (item.publishedAt === null) {
      return [
        { label: t('departments.edit'), onClick: edit },
        { label: t('calendars.publish'), onClick: () => show({ what: 'publish', item }) },
        { label: t('calendars.delete'), onClick: () => show({ what: 'delete', item }) },
      ];
    }

    const isNewest = !data?.some((other) => other.seriesId === item.seriesId && other.number > item.number);
    return isNewest ? [{ label: t('calendars.next'), onClick: edit }] : [];
  };
  const asked = open?.what === 'publish' || open?.what === 'delete' ? open : null;
  const answer = asked?.what === 'publish' ? publish : remove;
  return (
    <Page
      title={t('calendars.title')}
      actions={<Button label={t('calendars.add')} variant="primary" onClick={() => show({ what: 'add' })} />}
    >
      <ProblemBanner error={error ?? publish.error ?? remove.error} />
      {(publish.isSuccess || remove.isSuccess) && <Done text={t('common.saved')} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('calendars.none')} />}
      {data && data.length > 0 && (
        <RecordTable<Row>
          aria-label={t('calendars.title')}
          data={data}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('calendars.calendar'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text weight="semibold">{item.name}</Text>
                  <Text type="supporting">{t('calendars.version', { number: item.number })}</Text>
                  {item.publishedAt === null
                    ? <HStack><Badge label={t('calendars.draft')} /></HStack>
                    : <Text type="supporting">{t('calendars.publishedAt', { date: dates.date(item.publishedAt) })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'hours',
              header: t('calendars.hours'),
              width: proportional(3, { minWidth: HOURS_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  {WEEKDAYS.filter((day) => item.hours.some((row) => row.day === day)).map((day) => (
                    <Text key={day}>{`${weekdayName(day, i18n.language)}: ${writeHours(item.hours, day)}`}</Text>
                  ))}
                  <Text type="supporting">{item.timeZone}</Text>
                  <Text type="supporting">{t('calendars.holidayCount', { count: item.holidays.length })}</Text>
                </VStack>
              ),
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => {
                const items = actionsOf(item);
                return items.length > 0 && <MoreMenu label={t('people.actionsFor', { name: `${item.name} ${item.number}` })} items={items} />;
              },
            },
          ]}
        />
      )}
      {(open?.what === 'add' || open?.what === 'edit') && (
        <CalendarDialog source={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={close}
        title={t(asked?.what === 'publish' ? 'calendars.publishTitle' : 'calendars.deleteTitle', { name: asked?.item.name ?? '' })}
        description={t(asked?.what === 'publish' ? 'calendars.publishQuestion' : 'calendars.deleteQuestion')}
        actionLabel={t(asked?.what === 'publish' ? 'calendars.publish' : 'calendars.delete')}
        actionVariant={asked?.what === 'publish' ? 'primary' : 'destructive'}
        cancelLabel={t('common.cancel')}
        isActionLoading={answer.isPending}
        onAction={() => asked && answer.mutate(asked.item)}
      />
    </Page>
  );
}
