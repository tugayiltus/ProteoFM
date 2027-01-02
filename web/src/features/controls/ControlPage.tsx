import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { Interval } from '../maintenance/labels';
import { ControlDialog } from './ControlDialog';
import { RecordDialog } from './RecordDialog';
import { CHECKS_ADDRESS, useControl, useControlRecords, useControls, type ControlPlanItem, type ControlRecordItem } from './controls';
import { AssetLink, Inspector, Notice, Outcome, PlanState } from './labels';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NOTE_WIDTH = 205;
const CELL_WIDTH = 140;

function Records({ id }: { id: string }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useControlRecords(id, page);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('checks.noRecords')}</Text>}
      {data && data.items.length > 0 && (
        <RecordTable<ControlRecordItem & Record<string, unknown>>
          aria-label={t('checks.records')}
          idKey="id"
          data={data.items}
          columns={[
            {
              key: 'performedOn', header: t('checks.performedOn'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ performedOn, dueOn }) => (
                <VStack gap={0}>
                  <Text>{day(performedOn)}</Text>
                  <Text type="supporting" color="secondary">{t('checks.wasDue', { day: day(dueOn) })}</Text>
                </VStack>
              ),
            },
            {
              key: 'outcome', header: t('inspections.result'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ outcome }) => <Outcome outcome={outcome} />,
            },
            {
              key: 'inspector', header: t('checks.inspector'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (record) => <Inspector of={record} />,
            },
            {
              key: 'note', header: t('checks.note'), width: proportional(2, { minWidth: NOTE_WIDTH }),
              renderCell: ({ note }) => <Text>{note ?? '–'}</Text>,
            },
            {
              key: 'recordedBy', header: t('workOrders.enteredBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ recordedBy, recordedAt }) => (
                <VStack gap={0}>
                  <Text>{recordedBy ?? t('workPage.formerMember')}</Text>
                  <Text type="supporting" color="secondary">{dateTime(recordedAt)}</Text>
                </VStack>
              ),
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('checks.records') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </VStack>
  );
}

function Details({ plan }: { plan: ControlPlanItem }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { asset, type, state, standard, unit, every, nextDueOn, reminderDays, lastPerformedOn, lastOutcome } = plan;
  return (
    <SettingsGroup title={t('requests.status')} help={t('checks.siteDay')}>
      <HStack><PlanState state={state} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.asset')}><AssetLink asset={asset} /></MetadataListItem>
        <MetadataListItem label={t('checks.typeLabel')}>{t(`checks.type.${type}`)}</MetadataListItem>
        <MetadataListItem label={t('checks.standard')}>{standard ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('checks.inspector')}><Inspector of={plan} /></MetadataListItem>
        <MetadataListItem label={t('workPage.every')}><Interval unit={unit} every={every} /></MetadataListItem>
        <MetadataListItem label={t('checks.nextDueOn')}>{day(nextDueOn)}</MetadataListItem>
        <MetadataListItem label={t('checks.reminder')}>{t('workPage.distanceDay', { count: reminderDays })}</MetadataListItem>
        <MetadataListItem label={t('checks.last')}>{lastPerformedOn ? day(lastPerformedOn) : t('common.never')}</MetadataListItem>
        {lastOutcome && <MetadataListItem label={t('checks.lastOutcome')}><Outcome outcome={lastOutcome} /></MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

/** One control that comes back: when it is due, who inspects, and everything that was found so far. */
export default function ControlPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { id = '' } = useParams();
  const { data, error } = useControl(id);
  const [open, setOpen] = useState<'record' | 'change' | null>(null);
  const close = () => setOpen(null);
  const canManage = data !== undefined && isAllowedIn(account, 'ManageAssets', data.facilityId);
  // The inspector may record too. The answer names a member, not an account, so the server says which controls are those of the reader.
  const mine = useControls({ asset: data?.asset.id ?? null, isMine: true, page: 1, isAsked: Boolean(data?.inspector) && !canManage });
  const canRecord = data !== undefined && data.state !== 'Inactive' && (canManage || mine.data?.items.some((one) => one.id === id));
  useFocusAfter(open !== null);
  return (
    <Page
      title={data?.title ?? t('checks.control')}
      actions={(
        <>
          {canRecord && <Button label={t('checks.record')} variant="primary" onClick={() => setOpen('record')} />}
          <MoreActions
            items={[
              canManage && { label: t('checks.changeControl'), onClick: () => setOpen('change') },
              { label: t('checks.all'), href: CHECKS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <ProblemBanner error={error ?? mine.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <Notice />
          <DetailColumns facts={<Details plan={data} />}>
            <SettingsGroup title={t('checks.records')} help={t('checks.recordsHelp')}><Records key={id} id={id} /></SettingsGroup>
          </DetailColumns>
          {open === 'record' && <RecordDialog plan={data} onClose={close} />}
          {open === 'change' && <ControlDialog plan={data} onClose={close} />}
        </>
      )}
    </Page>
  );
}
