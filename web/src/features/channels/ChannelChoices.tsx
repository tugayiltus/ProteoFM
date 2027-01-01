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
import { CountDialog } from './CountDialog';
import { channelAddress, type ChannelDetails } from './channels';

const CELL_WIDTH = 150;

/** Which channel counts for the meter, now and before. */
export function ChannelChoices({ details, canManage }: { details: ChannelDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [isOpen, setIsOpen] = useState(false);
  const { channel: { isActive, counts }, choices } = details;
  // A channel that counts has no button for it any more.
  useFocusAfter(isOpen);
  return (
    <VStack gap={3}>
      <HStack gap={3} justify="between" wrap="wrap">
        <Heading level={2}>{t('channels.choices')}</Heading>
        {canManage && isActive && !counts && <Button label={t('channels.letCount')} onClick={() => setIsOpen(true)} />}
      </HStack>
      <Text>{t('channels.oneCounts')}</Text>
      {choices.length === 0 && <Text>{t('channels.noChoice')}</Text>}
      {choices.length > 0 && (
        <RecordTable<ChannelDetails['choices'][number] & Record<string, unknown>>
          aria-label={t('channels.choices')}
          idKey="validFrom"
          data={choices}
          columns={[
            {
              key: 'channelName', header: t('channels.channel'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ channelId, channelName }) => <Link href={channelAddress(channelId)}>{channelName}</Link>,
            },
            {
              key: 'validFrom', header: t('channels.countsFrom'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ validFrom }) => <Text>{dateTime(validFrom)}</Text>,
            },
            {
              key: 'chosenBy', header: t('channels.chosenBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ chosenBy, reason }) => (
                <Text>{chosenBy ?? t(reason ? 'workPage.formerMember' : 'channels.firstChannel')}</Text>
              ),
            },
            {
              key: 'reason', header: t('measurements.reason'), width: proportional(2, { minWidth: CELL_WIDTH }),
              renderCell: ({ reason }) => <Text>{reason}</Text>,
            },
          ]}
        />
      )}
      {isOpen && <CountDialog details={details} onClose={() => setIsOpen(false)} />}
    </VStack>
  );
}
