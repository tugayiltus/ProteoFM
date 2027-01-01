import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { assetAddress } from '../assets/assets';
import { locationAddress } from '../locations/locations';
import { useAmounts } from '../meters/useAmounts';
import { measurementAddress, type MeasurementItem } from './measurements';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 150;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 190;

/** The place of a measurement as a link. */
export function PlaceLink({ asset, location }: { asset: MeasurementItem['asset']; location: { id: string; name: string } | null }) {
  const { t } = useTranslation();
  return (
    <>
      {asset && <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>}
      {location && <Link href={locationAddress(location.id)}>{location.name}</Link>}
    </>
  );
}

/** What is wrong with a measurement, always in words. */
function State({ item: { isActive, isOverdue, alarmSince, waitingReadings } }: { item: MeasurementItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const isQuiet = isActive && !isOverdue && !alarmSince && waitingReadings === 0;
  return (
    <VStack gap={1}>
      {alarmSince && (
        <HStack gap={1} wrap="wrap">
          <Badge variant="error" label={t('measurements.alarm')} />
          <Text type="supporting">{t('measurements.since', { at: dateTime(alarmSince) })}</Text>
        </HStack>
      )}
      {isOverdue && <HStack><Badge variant="error" label={t('measurements.late')} /></HStack>}
      {waitingReadings > 0 && <HStack><Badge variant="warning" label={t('measurements.waitingCount', { count: waitingReadings })} /></HStack>}
      {!isActive && <HStack><Badge label={t('locations.inactive')} /></HStack>}
      {isQuiet && <Text>{t('measurements.inOrder')}</Text>}
    </VStack>
  );
}

/** Measurements with their present value and what is wrong with them. */
export function MeasurementTable({ label, items, hasPlace = true }: { label: string; items: MeasurementItem[]; hasPlace?: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  return (
    <RecordTable<MeasurementItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'name', header: t('locations.name'), width: proportional(1.8, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name, kind }) => (
            <VStack gap={0}>
              <Link href={measurementAddress(id)}>{name}</Link>
              <Text type="supporting" color="secondary">{kind}</Text>
            </VStack>
          ),
        },
        {
          key: 'present', header: t('meters.present'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ present, unit }) => (
            <VStack gap={0}>
              <Text>{present ? amount(present.value, unit) : t('meters.noReading')}</Text>
              {present && <Text type="supporting" color="secondary">{dateTime(present.observedAt)}</Text>}
            </VStack>
          ),
        },
        {
          key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: (item) => <State item={item} />,
        },
        ...(hasPlace ? [{
          key: 'place', header: t('measurements.place'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ asset, location }: MeasurementItem) => (
            <VStack gap={0}>
              <PlaceLink asset={asset} location={location} />
              <Text type="supporting" color="secondary">{(asset ?? location)?.code}</Text>
            </VStack>
          ),
        }] : []),
        {
          key: 'team', header: t('approvals.team'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ team }) => <Text>{team.name}</Text>,
        },
        {
          key: 'nextReadingAt', header: t('meters.next'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ nextReadingAt }) => <Text>{dateTime(nextReadingAt)}</Text>,
        },
      ]}
    />
  );
}
