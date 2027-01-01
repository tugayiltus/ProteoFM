import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, type AssetDetails } from '../assets/assets';
import { ChannelState } from '../channels/ChannelState';
import { channelAddress } from '../channels/channels';
import { useUseColumns } from '../channels/useUseColumns';
import { useAmounts } from '../meters/useAmounts';
import { downtimeAddress } from '../reliability/reliability';
import { useStatusName } from '../workOrders/useStatusName';
import { workOrderAddress } from '../workOrders/workOrders';
import { EndAlarmDialog } from './EndAlarmDialog';
import { useSignals, type MachineAlarmItem, type SignalChannel, type SubmeterUse } from './machines';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const WORK_WIDTH = 220;

type AlarmRow = MachineAlarmItem & Record<string, unknown>;
type ChannelRow = SignalChannel & { id: string } & Record<string, unknown>;
type SubmeterRow = SubmeterUse & Record<string, unknown>;
interface AlarmsProps { asset: AssetDetails; alarms: readonly MachineAlarmItem[]; total: number }

function Alarms({ asset, alarms, total }: AlarmsProps) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const [open, setOpen] = useState<MachineAlarmItem | null>(null);
  // An alarm that is over leaves the list together with its button. The button of the next one takes its place.
  const firstEnd = useRef<HTMLButtonElement>(null);
  useFocusAfter(open !== null, firstEnd);
  const time = (instant: string) => dateTimeIn(asset.timeZone, instant);
  const canEnd = isAllowedIn(account, 'ManageWorkOrders', asset.facilityId);
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2}>{t('machines.openAlarms')}</Heading>
      {total > alarms.length && <Text>{t('machines.alarmsCut', { shown: alarms.length, total })}</Text>}
      {alarms.length === 0 ? <EmptyState title={t('machines.noAlarms')} headingLevel={3} /> : (
        <RecordTable<AlarmRow>
          aria-label={t('machines.openAlarms')}
          idKey="id"
          data={[...alarms]}
          columns={[
            {
              key: 'code', header: t('machines.message'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ code, meaning, kind }) => (
                <VStack gap={0}>
                  <Text>{code}</Text>
                  <Text>{meaning ?? t('machines.noMeaning')}</Text>
                  <Text type="supporting" color="secondary">{t(`machines.kinds.${kind}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'device', header: t('machines.key'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ device, sourceSystem }) => <Text>{`${device}, ${sourceSystem}`}</Text>,
            },
            {
              key: 'openedAt', header: t('machines.since'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ openedAt }) => <Text>{time(openedAt)}</Text>,
            },
            {
              key: 'work', header: t('reliability.work'), width: proportional(2, { minWidth: WORK_WIDTH }),
              renderCell: ({ downtimeId, work }) => (
                <VStack gap={1}>
                  {downtimeId ? <Link href={downtimeAddress(asset.id)}>{t('machines.toDowntime')}</Link> : <Text>{t('machines.noDowntime')}</Text>}
                  {work && <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link>}
                  {work && <Text type="supporting" color="secondary">{statusName(work.status)}</Text>}
                </VStack>
              ),
            },
            ...(canEnd ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (item: AlarmRow) => (
                <Button
                  ref={item.id === alarms[0]?.id ? firstEnd : undefined}
                  label={`${t('machines.endAlarm')}: ${item.code}, ${time(item.openedAt)}`}
                  onClick={() => setOpen(item)}
                >
                  {t('machines.endAlarm')}
                </Button>
              ),
            }] : []),
          ]}
        />
      )}
      {open && <EndAlarmDialog alarm={open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}

function LastValues({ channels, timeZone }: { channels: readonly SignalChannel[]; timeZone: string }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const { dateTimeIn } = useDates();
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2}>{t('machines.lastValues')}</Heading>
      {channels.length === 0 ? <EmptyState title={t('machines.noChannels')} headingLevel={3} /> : (
        <RecordTable<ChannelRow>
          aria-label={t('machines.lastValues')}
          idKey="id"
          data={channels.map((one) => ({ ...one, id: one.channel.id }))}
          columns={[
            {
              key: 'channel', header: t('locations.name'), width: proportional(2, { minWidth: CELL_WIDTH }),
              renderCell: ({ channel }) => <Link href={channelAddress(channel.id)}>{channel.name}</Link>,
            },
            {
              key: 'lastValue', header: t('channels.lastValue'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ lastValue, unit }) => <Text>{lastValue === null ? t('channels.noValue') : amount(lastValue, unit)}</Text>,
            },
            {
              key: 'quality', header: t('channels.quality'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ lastQuality }) => <Text>{lastQuality ? t(`channels.qualities.${lastQuality}`) : '–'}</Text>,
            },
            {
              key: 'measuredAt', header: t('channels.measuredAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ channel: { lastSampleAt } }) => <Text>{lastSampleAt ? dateTimeIn(timeZone, lastSampleAt) : '–'}</Text>,
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ channel }) => <ChannelState channel={channel} />,
            },
          ]}
        />
      )}
    </VStack>
  );
}

function Submeters({ submeters }: { submeters: readonly SubmeterUse[] }) {
  const { t } = useTranslation();
  const uses = useUseColumns<SubmeterRow>(({ unit }) => unit);
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2}>{t('machines.submeters')}</Heading>
      <RecordTable<SubmeterRow>
        aria-label={t('machines.submeters')}
        idKey="id"
        data={submeters.map((one) => ({ ...one }))}
        columns={[
          {
            key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: CELL_WIDTH }),
            renderCell: ({ name }) => <Text>{name}</Text>,
          },
          ...uses,
        ]}
      />
    </VStack>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const { data, error } = useSignals(asset.id);
  return (
    <Page
      title={`${t('machines.signals')}: ${sampleName(t, asset)}`}
      actions={<Link href={assetAddress(asset.id)}>{t('reliability.backToAsset')}</Link>}
    >
      <Text>{t('machines.onlyReads')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Alarms asset={asset} alarms={data.openAlarms} total={data.openAlarmCount} />}
      {data && <LastValues channels={data.channels} timeZone={asset.timeZone} />}
      {data && data.submeters.length > 0 && <Submeters submeters={data.submeters} />}
    </Page>
  );
}

/** What the machines and sensors of one asset say now. */
export default function AssetSignalsPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}
