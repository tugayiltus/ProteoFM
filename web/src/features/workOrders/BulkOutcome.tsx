import { Banner } from '@astryxdesign/core/Banner';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { problemText } from '../../shell/problemText';
import type { useBulk } from './useBulk';

/** Tells how many records are changed and why the others are not. */
export function BulkOutcome({ outcome }: { outcome: NonNullable<ReturnType<typeof useBulk>['outcome']> }) {
  const { t } = useTranslation();
  const { done, refused } = outcome;
  return (
    <VStack gap={2}>
      {done > 0 && <Done text={t('workOrders.bulkDone', { count: done })} />}
      {refused.length > 0 && (
        <>
          <Banner role="alert" status="warning" container="card" title={t('workOrders.bulkRefused', { count: refused.length })} />
          <List aria-label={t('workOrders.bulkRefused', { count: refused.length })}>
            {refused.map(({ id, title, code }) => <ListItem key={id} label={title} description={<Text type="supporting">{problemText(t, code)}</Text>} />)}
          </List>
        </>
      )}
    </VStack>
  );
}
