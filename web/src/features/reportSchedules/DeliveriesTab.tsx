import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { canCancel, canRetry, FORMAT_NAMES, NO_ADDRESS, runAddress, useRuns, useSendSchedule, type ReportRunItem, type ReportRunState } from './schedules';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

const TONES: Readonly<Record<ReportRunState, BadgeProps['variant']>> = {
  Waiting: 'info', Sent: 'success', Refused: 'warning', Failed: 'error', Cancelled: 'neutral',
};

/** The server keeps only the name of the fault, which says nothing to most people. */
const MAIL_FAULTS: Readonly<Partial<Record<string, 'noAddress' | 'mailUnreachable' | 'mailRefused' | 'mailSignIn'>>> = {
  [NO_ADDRESS]: 'noAddress',
  SocketException: 'mailUnreachable',
  TimeoutException: 'mailUnreachable',
  IOException: 'mailUnreachable',
  SmtpProtocolException: 'mailUnreachable',
  SmtpCommandException: 'mailRefused',
  AuthenticationException: 'mailSignIn',
};

type Row = ReportRunItem & Record<string, unknown>;

/** What became of each delivery. Who planned it can try it again or cancel it. */
export function DeliveriesTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { day, dateTime } = useDates();
  const send = useSendSchedule();
  const schedule = address.id('schedule');
  const { data, error } = useRuns(schedule, address.page);
  const [asked, setAsked] = useState<ReportRunItem | null>(null);
  const retry = useMutation({
    mutationFn: ({ id, version }: ReportRunItem) => send(['retry-report-run', orgId, id, version], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/report-runs/{id}/retry', { params: { path: { orgId, id } }, headers, body: { version } }))
    )),
  });
  const cancel = useMutation({
    mutationFn: ({ id, version }: ReportRunItem) => send(['cancel-report-run', orgId, id, version], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/report-runs/{id}/cancel', { params: { path: { orgId, id } }, headers, body: { version } }))
    )),
    onSettled: () => setAsked(null),
  });
  // The last answer counts. An error of the other action before it says nothing any more.
  const repeat = (run: ReportRunItem) => {
    cancel.reset();
    retry.mutate(run);
  };
  const ask = (run: ReportRunItem) => {
    retry.reset();
    cancel.reset();
    setAsked(run);
  };
  const failure = retry.error ?? cancel.error;
  const reasonOf = ({ lastError, state }: ReportRunItem) => {
    if (state === 'Refused') {
      return t('reportSchedules.refusedHelp');
    }

    if (!lastError) {
      return null;
    }

    return t(`reportSchedules.${MAIL_FAULTS[lastError] ?? 'mailUnknown'}`);
  };
  const times = ({ sentAt, expiresAt, downloadedAt, nextTryAt, attempts, state }: ReportRunItem) => [
    ...(attempts > 1 ? [t('reportSchedules.attempts', { number: attempts })] : []),
    ...(state === 'Failed' && nextTryAt ? [t('reportSchedules.nextTry', { time: dateTime(nextTryAt) })] : []),
    ...(sentAt ? [t('reportSchedules.sentAt', { time: dateTime(sentAt) })] : []),
    ...(state === 'Sent' && expiresAt ? [t('reportSchedules.linkUntil', { time: dateTime(expiresAt) })] : []),
    ...(downloadedAt ? [t('reportSchedules.downloadedAt', { time: dateTime(downloadedAt) })] : []),
  ];
  return (
    <VStack gap={4}>
      <Text>{t('reportSchedules.deliveriesHelp')}</Text>
      {schedule && (
        <HStack><Button label={t('reportSchedules.allDeliveries')} onClick={() => address.change('schedule', null)} /></HStack>
      )}
      <ProblemBanner error={failure} />
      <Unconfirmed error={failure} />
      {retry.isSuccess && <Done text={t('reportSchedules.sentAgain')} />}
      <ListFrame address={address} none={t('reportSchedules.noDeliveries')} error={error} data={data}>
        <RecordTable<Row>
          aria-label={t('reportSchedules.deliveries')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ id, name, reportName, format, canDownload }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{canDownload ? <Link href={runAddress(id)}>{name}</Link> : name}</Text>
                  <Text color="secondary">{`${reportName}, ${FORMAT_NAMES[format]}`}</Text>
                </VStack>
              ),
            },
            {
              key: 'period', header: t('reportSchedules.period'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ periodFrom, periodTo }) => (
                <Text>{periodFrom === periodTo ? day(periodFrom) : t('period.span', { from: day(periodFrom), to: day(periodTo) })}</Text>
              ),
            },
            {
              key: 'recipientName', header: t('reportSchedules.recipient'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ isOwn, recipientName }) => (
                <Text>{recipientName ?? t(isOwn ? 'reportSchedules.unknownPerson' : 'reportSchedules.toYou')}</Text>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(3, { minWidth: TEXT_WIDTH }),
              renderCell: (run) => {
                const reason = reasonOf(run);
                return (
                  <VStack gap={1}>
                    <HStack><Badge variant={TONES[run.state]} label={t(`reportSchedules.run.${run.state}`)} /></HStack>
                    {reason && <Text>{reason}</Text>}
                    {times(run).map((text) => <Text key={text} color="secondary">{text}</Text>)}
                  </VStack>
                );
              },
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (run) => {
                const items = [
                  ...(canRetry(run) ? [{ label: t('common.retry'), onClick: () => repeat(run) }] : []),
                  ...(canCancel(run) ? [{ label: t('reportSchedules.cancel'), onClick: () => ask(run) }] : []),
                ];
                return items.length > 0 && <MoreMenu label={t('people.actionsFor', { name: run.name })} items={items} />;
              },
            },
          ]}
        />
      </ListFrame>
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('reportSchedules.cancel')}
        description={t(asked?.state === 'Sent' ? 'reportSchedules.cancelSentQuestion' : 'reportSchedules.cancelQuestion')}
        actionLabel={t('reportSchedules.cancel')}
        actionVariant="destructive"
        cancelLabel={t('common.back')}
        isActionLoading={cancel.isPending}
        onAction={() => asked && cancel.mutate(asked)}
      />
    </VStack>
  );
}
