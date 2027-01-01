import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { placeName } from '../assets/assets';
import { useAllRequestCategories, type RequestCategoryItem } from '../workCatalog/workCatalog';
import { PlacementDialog } from './PlacementDialog';
import { inTreeOrder } from './tree';

/** The narrowest columns, in pixels. */
const NAME_WIDTH = 220;
const POSITION_WIDTH = 90;
const ACTION_WIDTH = 150;

type Row = { id: string; category: RequestCategoryItem; path: string[] };

/** The categories in the order in which people find them, each one with the names above it. */
export function CategoryTree({ canManage }: { canManage: boolean }) {
  const { t } = useTranslation();
  const { data, error } = useAllRequestCategories();
  const [open, setOpen] = useState<RequestCategoryItem | null>(null);
  const rows = inTreeOrder(data ?? []).map((one): Row => ({ id: one.category.id, ...one }));
  return (
    <VStack gap={4}>
      <Text type="supporting" color="secondary">{t('requestCatalog.treeHelp')}</Text>
      <HStack><Link href="/admin/request-categories">{t('requestCatalog.toCategories')}</Link></HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('requestCatalog.noCategories')} />}
      {rows.length > 0 && (
        <RecordTable<Row & Record<string, unknown>>
          aria-label={t('requestCatalog.categories')}
          idKey="id"
          data={rows}
          columns={[
            {
              key: 'name', header: t('requestCatalog.category'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ category, path }) => (
                <VStack gap={0}>
                  {path.length > 0 && <Text type="supporting" color="secondary">{placeName(path)}</Text>}
                  <Text weight="semibold">{category.name}</Text>
                  <HStack gap={1} wrap="wrap">
                    {!category.isActive && <Badge label={t('departments.inactive')} />}
                    {category.isSensitive && <Badge variant="warning" label={t('requestCatalog.isSensitive')} />}
                  </HStack>
                </VStack>
              ),
            },
            {
              key: 'description', header: t('requests.description'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ category }) => <Text>{category.description ?? '–'}</Text>,
            },
            {
              key: 'position', header: t('requestCatalog.position'), width: proportional(1, { minWidth: POSITION_WIDTH }),
              renderCell: ({ category }) => <Text>{category.position}</Text>,
            },
            ...(canManage ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ category }: Row) => (
                <Button label={t('requestCatalog.placementOf', { name: category.name })} onClick={() => setOpen(category)}>{t('requestCatalog.place')}</Button>
              ),
            }] : []),
          ]}
        />
      )}
      {open && <PlacementDialog key={open.id} category={open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
