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
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { Turned } from '../../shell/Turned';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { ClosureCodeDialog } from './ClosureCodeDialog';
import { useRefreshClosureCodes, useClosureCodes, type ClosureCodeItem } from './workCatalog';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const ACTIONS_WIDTH = 90;

type Row = ClosureCodeItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'deactivate'; item: ClosureCodeItem } | null;

/** How work can end. A technician chooses one of them when the work is delivered. */
export default function ClosureCodesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const { data, error } = useClosureCodes({ ...address, search: useDebounced(address.search) });
  const refresh = useRefreshClosureCodes();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: ClosureCodeItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/closure-codes/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/closure-codes/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  /** A new action takes the message of the last one away. */
  const show = (next: Open) => {
    state.reset();
    setOpen(next);
  };
  const canManage = isAllowed(account, 'ManageCategories');
  const closing = open?.what === 'deactivate' ? open.item : null;
  return (
    <Page
      title={t('closureCodes.title')}
      actions={canManage && <Button label={t('closureCodes.add')} variant="primary" onClick={() => show({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      {state.isSuccess && <Done text={t('common.saved')} />}
      <ListFrame
        address={address}
        searchLabel={t('closureCodes.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('closureCodes.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('closureCodes.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('closureCodes.code'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text weight="semibold">{item.name}</Text>
                  {!item.isActive && <HStack><Badge label={t('departments.inactive')} /></HStack>}
                </VStack>
              ),
            },
            ...(canManage ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: Row) => (
                <RowMenu
                  name={item.name}
                  isActive={item.isActive}
                  items={[{ label: t('departments.edit'), onClick: () => show({ what: 'edit', item }) }]}
                  onActivate={() => state.mutate(item)}
                  onDeactivate={() => show({ what: 'deactivate', item })}
                />
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && (
        <ClosureCodeDialog code={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={close}
        title={t('departments.deactivateTitle', { name: closing?.name ?? '' })}
        description={t('closureCodes.question')}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
