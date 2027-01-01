import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowed } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { SampleMark } from '../../shell/SampleMark';
import { Turned } from '../../shell/Turned';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { CategoryDialog } from './CategoryDialog';
import { FieldsDialog } from './FieldsDialog';
import { useCategories, useRefreshCategories, type CategoryItem } from './categories';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const FIELDS_WIDTH = 200;
const ACTIONS_WIDTH = 90;

type CategoryRow = CategoryItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'fields' | 'deactivate'; item: CategoryItem } | null;

/** The kinds of assets and the fields that each kind has. */
export default function CategoriesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const { data, error } = useCategories({ ...address, search: useDebounced(address.search) });
  const refresh = useRefreshCategories();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: CategoryItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/asset-categories/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/asset-categories/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  const canManage = isAllowed(account, 'ManageCategories');
  const closing = open?.what === 'deactivate' ? open.item : null;
  const labels = ({ attributes }: CategoryItem) => attributes.filter(({ isActive }) => isActive).map(({ label }) => label).join(', ');
  return (
    <Page
      title={t('categories.title')}
      actions={canManage && <Button label={t('categories.add')} variant="primary" onClick={() => setOpen({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      <ListFrame
        address={address}
        searchLabel={t('departments.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('categories.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<CategoryRow>
          aria-label={t('categories.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('categories.category'),
              width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: ({ name, code, isActive, isSample }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{code}</Text>
                  {(isSample || !isActive) && (
                    <HStack gap={1} wrap="wrap">
                      {isSample && <SampleMark />}
                      {!isActive && <Badge label={t('departments.inactive')} />}
                    </HStack>
                  )}
                </VStack>
              ),
            },
            {
              key: 'attributes',
              header: t('categories.fields'),
              width: proportional(2, { minWidth: FIELDS_WIDTH }),
              renderCell: (item) => {
                const names = labels(item);
                return names ? <Text>{names}</Text> : <Text color="secondary">{t('categories.noFields')}</Text>;
              },
            },
            ...(canManage ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: CategoryRow) => (
                <RowMenu
                  name={item.name}
                  isActive={item.isActive}
                  items={[
                    { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', item }) },
                    { label: t('categories.fields'), onClick: () => setOpen({ what: 'fields', item }) },
                  ]}
                  onActivate={() => state.mutate(item)}
                  onDeactivate={() => setOpen({ what: 'deactivate', item })}
                />
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && (
        <CategoryDialog category={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      {open?.what === 'fields' && <FieldsDialog category={open.item} onClose={close} />}
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={close}
        title={t('departments.deactivateTitle', { name: closing?.name ?? '' })}
        description={t('categories.question')}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
