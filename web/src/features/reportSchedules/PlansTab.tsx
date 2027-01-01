import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isLocale } from '../../i18n';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useCatalogue } from '../reportCatalogue/catalogue';
import { timeOf } from '../workOrders/repetition';
import { nameOfWeekday } from '../workforce/weekdays';
import { ScheduleDialog } from './ScheduleDialog';
import { DELIVERIES_TAB, FORMAT_NAMES, useSchedules, useSendSchedule, type ReportScheduleItem } from './schedules';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type Row = ReportScheduleItem & Record<string, unknown>;

/** The own plans, with the next delivery and the reason why one does not run. */
export function PlansTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const { organization } = useSignedIn();
  const { day, dateTimeIn } = useDates();
  const send = useSendSchedule();
  const { data: tree } = useLocationTree();
  const { data: reports, error: reportsError } = useCatalogue();
  const { data, error } = useSchedules(address.page);
  const [open, setOpen] = useState<{ schedule: ReportScheduleItem | null } | null>(null);
  const [asked, setAsked] = useState<ReportScheduleItem | null>(null);
  const stop = useMutation({
    mutationFn: ({ id, version }: ReportScheduleItem) => send(['stop-report-schedule', orgId, id, version], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/report-schedules/{id}/stop', { params: { path: { orgId, id } }, headers, body: { version } }))
    )),
    onSettled: () => setAsked(null),
  });
  const zoneOf = ({ facilityId }: ReportScheduleItem) => tree?.find(({ id }) => id === facilityId)?.timeZone ?? organization.timeZone;
  const whenOf = ({ frequency, day: on, minute }: ReportScheduleItem) => t(`reportSchedules.when.${frequency}`, {
    day: frequency === 'Weekly' ? nameOfWeekday(on ?? 0, i18n.language) : on, time: timeOf(minute),
  });
  const add = <Button label={t('reportSchedules.add')} variant="primary" isDisabled={!reports} onClick={() => setOpen({ schedule: null })} />;
  return (
    <VStack gap={4}>
      <Text>{t('reportSchedules.help')}</Text>
      <HStack>{add}</HStack>
      <ProblemBanner error={stop.error ?? reportsError} />
      <Unconfirmed error={stop.error} />
      <ListFrame address={address} none={t('reportSchedules.none')} error={error} data={data}>
        <RecordTable<Row>
          aria-label={t('reportSchedules.plans')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name, reportName, format, language }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{`${reportName}, ${FORMAT_NAMES[format]}`}</Text>
                  {isLocale(language) && (
                    <Text color="secondary">{t('reportSchedules.inLanguage', { language: t(`language.${language}`) })}</Text>
                  )}
                </VStack>
              ),
            },
            {
              key: 'frequency', header: t('reportSchedules.frequency'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text>{whenOf(item)}</Text>
                  <Text color="secondary">{zoneOf(item)}</Text>
                  {item.nextRunAt && <Text>{t('reportSchedules.next', { time: dateTimeIn(zoneOf(item), item.nextRunAt) })}</Text>}
                  <Text color="secondary">{t('reportSchedules.until', { day: day(item.validUntil) })}</Text>
                </VStack>
              ),
            },
            {
              key: 'recipients', header: t('reportSchedules.recipients'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ recipients }) => (
                <VStack gap={0}>
                  {recipients.map(({ id, name, isEntitled }) => {
                    const shown = name ?? t('reportSchedules.unknownPerson');
                    return <Text key={id}>{isEntitled ? shown : t('reportSchedules.withoutRight', { name: shown })}</Text>;
                  })}
                </VStack>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ state }) => (
                <VStack gap={1}>
                  <HStack><Badge variant={state === 'Active' ? 'success' : 'neutral'} label={t(`reportSchedules.state.${state}`)} /></HStack>
                  {state === 'OwnerWithoutRight' && <Text>{t('reportSchedules.ownerHelp')}</Text>}
                </VStack>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => (
                <MoreMenu
                  label={t('people.actionsFor', { name: item.name })}
                  items={[
                    ...(reports ? [{
                      label: t(item.state === 'Active' ? 'reportSchedules.change' : 'reportSchedules.restart'), onClick: () => setOpen({ schedule: item }),
                    }] : []),
                    { label: t('reportSchedules.showDeliveries'), onClick: () => address.changeAll({ tab: DELIVERIES_TAB, schedule: item.id }) },
                    ...(item.state === 'Active' ? [{ label: t('reportSchedules.stop'), onClick: () => setAsked(item) }] : []),
                  ]}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {open && reports && <ScheduleDialog schedule={open.schedule} reports={reports} onClose={() => setOpen(null)} />}
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('reportSchedules.stopTitle', { name: asked?.name ?? '' })}
        description={t('reportSchedules.stopQuestion')}
        actionLabel={t('reportSchedules.stop')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={stop.isPending}
        onAction={() => asked && stop.mutate(asked)}
      />
    </VStack>
  );
}
