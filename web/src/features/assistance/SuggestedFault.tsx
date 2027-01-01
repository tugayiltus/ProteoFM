import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { PROCEDURES_ADDRESS } from '../procedures/procedures';
import { workOrderAddress } from '../workOrders/workOrders';
import { SuggestedField } from './SuggestedFields';
import type { SuggestionItem } from './suggestions';

/** What is seen, what it could be, what speaks for it and what a person has confirmed are four different things. */
export function SuggestedFault({ item: { fields, grounds, confirmedCause } }: { item: SuggestionItem }) {
  const { t } = useTranslation();
  const field = (name: string) => {
    const found = fields.find((one) => one.name === name);
    return found ? <SuggestedField field={found} /> : <Text>–</Text>;
  };
  return (
    <SettingsGroup title={t('suggestions.fault')} help={t('suggestions.faultHelp')}>
      <VStack gap={4}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('suggestions.symptom')}>{field('symptom')}</MetadataListItem>
          <MetadataListItem label={t('suggestions.class')}>{field('categoryId')}</MetadataListItem>
          <MetadataListItem label={t('suggestions.confirmedCause')}>
            <Text>{confirmedCause ?? t('suggestions.noConfirmedCause')}</Text>
          </MetadataListItem>
        </MetadataList>
        {grounds.length === 0 ? <Text>{t('suggestions.noGrounds')}</Text> : (
          <List header={t('suggestions.grounds')}>
            {grounds.map(({ kind, id, number, title, text, isCited }) => (
              <ListItem
                key={`${kind}-${id}`}
                label={<Link href={kind === 'Work' ? workOrderAddress(id) : `${PROCEDURES_ADDRESS}/${id}`}>{`${number} ${title}`}</Link>}
                description={<Text type="supporting">{`${t(`suggestions.groundKinds.${kind}`)} · ${text}`}</Text>}
                endContent={isCited && <Badge variant="info" label={t('suggestions.cited')} />}
              />
            ))}
          </List>
        )}
      </VStack>
    </SettingsGroup>
  );
}
