import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { placeName } from '../assets/assets';
import { usePool, type PoolItem } from '../workforce/schedule';
import type { DayFilter } from './fieldService';

/** The work of the site that nobody has yet. Each one can be given a person and a time without a mouse. */
export function OpenWork({ filter, onPlan }: { filter: DayFilter; onPlan: (item: PoolItem) => void }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, error } = usePool(filter, 'Unassigned', null, '', page);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('fieldService.openWork')}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('fieldService.noOpenWork')}</Text>}
      {data && data.items.length > 0 && (
        <List hasDividers aria-label={t('fieldService.openWork')}>
          {data.items.map((item) => {
            const { id, title, number, priority, place, isSample } = item.work;
            return (
              <ListItem
                key={id}
                label={title}
                description={(
                  <VStack gap={1}>
                    <HStack gap={2} wrap="wrap" vAlign="center">
                      {isSample && <SampleMark />}
                      <Text color="secondary">{number}</Text>
                      <Text color="secondary">{`${t('requestCategories.priority')}: ${t(`priority.${priority}`)}`}</Text>
                    </HStack>
                    <Text color="secondary">{placeName(place)}</Text>
                  </VStack>
                )}
                endContent={<Button label={t('fieldService.planVisitFor', { work: title })} onClick={() => onPlan(item)}>{t('fieldService.planVisit')}</Button>}
              />
            );
          })}
        </List>
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('fieldService.openWorkPages')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
