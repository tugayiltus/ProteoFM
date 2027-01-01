import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { PlaceLink } from '../measurements/MeasurementTable';
import { RemoveDialog } from './RemoveDialog';
import { channelAddress, removalOf, type ChannelDetails, type SensorPlacement } from './channels';

const CELL_WIDTH = 150;

/** Where the sensor of a channel is now and where it was before, the latest place first. */
export function SensorPlacements({ details, canManage }: { details: ChannelDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [isOpen, setIsOpen] = useState(false);
  const { channel, placements, hidesPlacements } = details;
  // A sensor that was removed has no button for it any more.
  useFocusAfter(isOpen);
  return (
    <VStack gap={3}>
      <HStack gap={3} justify="between" wrap="wrap">
        <Heading level={2}>{t('channels.placements')}</Heading>
        {canManage && !removalOf(details) && <Button label={t('channels.remove')} onClick={() => setIsOpen(true)} />}
      </HStack>
      <Text>{t('channels.placementsHelp')}</Text>
      {hidesPlacements && <Text>{t('channels.hiddenPlaces')}</Text>}
      <RecordTable<SensorPlacement & Record<string, unknown>>
        aria-label={t('channels.placements')}
        idKey="channelId"
        data={placements}
        columns={[
          {
            key: 'meter', header: t('measurements.place'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ channelId, meter }) => (
              <VStack gap={2}>
                <PlaceLink asset={meter.asset} location={meter.location} />
                {channelId === channel.id
                  ? <Text type="supporting" color="secondary">{meter.name}</Text>
                  : <Link href={channelAddress(channelId)}>{meter.name}</Link>}
              </VStack>
            ),
          },
          {
            key: 'installedAt', header: t('channels.placedFrom'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ installedAt }) => <Text>{installedAt ? dateTime(installedAt) : t('channels.fromStart')}</Text>,
          },
          {
            key: 'removedAt', header: t('channels.placedUntil'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ removedAt }) => <Text>{removedAt ? dateTime(removedAt) : t('channels.stillThere')}</Text>,
          },
          {
            key: 'removedBy', header: t('channels.removedBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ removedAt, removedBy }) => <Text>{removedAt ? removedBy ?? t('workPage.formerMember') : ''}</Text>,
          },
          {
            key: 'reason', header: t('measurements.reason'), width: proportional(2, { minWidth: CELL_WIDTH }),
            renderCell: ({ reason }) => <Text>{reason}</Text>,
          },
        ]}
      />
      {isOpen && <RemoveDialog details={details} onClose={() => setIsOpen(false)} />}
    </VStack>
  );
}
