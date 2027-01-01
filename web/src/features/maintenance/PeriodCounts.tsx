import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { PERIOD_STATUSES, type PeriodCount, type PeriodStatus } from './maintenance';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 140;
const COUNT_WIDTH = 100;

/** How the periods spread over the categories. Each number opens the list of what it counts. */
export function PeriodCounts({ counts, linkTo }: { counts: PeriodCount[]; linkTo: (category: string, status: PeriodStatus) => string }) {
  const { t } = useTranslation();
  const categories = [...new Map(counts.map(({ category }) => [category.id, category])).values()];
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('maintenance.counts')}</Heading>
      <FigureTable<PeriodCount['category'] & Record<string, unknown>>
        aria-label={t('maintenance.counts')}
        idKey="id"
        data={categories}
        columns={[
          { key: 'name', header: t('categories.category'), width: proportional(2, { minWidth: NAME_WIDTH }) },
          ...PERIOD_STATUSES.map((status) => ({
            key: status,
            header: t(`maintenance.status.${status}`),
            width: proportional(1, { minWidth: COUNT_WIDTH }),
            renderCell: ({ id, name }: PeriodCount['category']) => {
              const count = counts.find((one) => one.category.id === id && one.status === status)?.count ?? 0;
              return count === 0
                ? <Text>0</Text>
                : <Link href={linkTo(id, status)} aria-label={`${name}, ${t(`maintenance.status.${status}`)}: ${count}`}>{String(count)}</Link>;
            },
          })),
        ]}
      />
    </VStack>
  );
}
