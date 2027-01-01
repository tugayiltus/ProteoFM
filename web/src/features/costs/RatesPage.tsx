import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useMoney } from '../purchasing/useMoney';
import { CostTabs } from './CostTabs';
import { NewRateDialog } from './NewRateDialog';
import { useRates, type RateItem } from './rates';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 140;

const ownerOf = ({ membershipId, skillId }: RateItem) => (membershipId ? 'person' : skillId ? 'skill' : 'facility');

/** What an hour costs. An old rate stays in the list, because the time of its days was counted with it. */
export default function RatesPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { day } = useDates();
  const { unitPrice } = useMoney();
  const [isAdding, setIsAdding] = useState(false);
  const { data, error } = useRates(address.page);
  return (
    <Page title={t('rates.title')} actions={<Button label={t('rates.add')} variant="primary" onClick={() => setIsAdding(true)} />}>
      <CostTabs />
      <Text color="secondary">{t('rates.help')}</Text>
      <ListFrame address={address} none={t('rates.none')} error={error} data={data}>
        <RecordTable<RateItem & Record<string, unknown>>
          aria-label={t('rates.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('rates.owner'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (rate) => (
                <VStack gap={1}>
                  <Text>{rate.name ?? t('rates.unknown')}</Text>
                  <Text color="secondary">{t(`rates.owners.${ownerOf(rate)}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'hourlyRate',
              header: t('rates.hourlyRate'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ hourlyRate, currency }) => <Text>{unitPrice(hourlyRate, currency)}</Text>,
            },
            {
              key: 'startsOn',
              header: t('rates.startsOn'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ startsOn, isCurrent }) => (
                <VStack gap={1}>
                  <Text>{day(startsOn)}</Text>
                  {isCurrent && <HStack><Badge variant="success" label={t('rates.current')} /></HStack>}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
      {isAdding && <NewRateDialog onClose={() => setIsAdding(false)} />}
    </Page>
  );
}
