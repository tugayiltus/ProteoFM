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
import { Turned } from '../../shell/Turned';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { FailureModeDialog } from './FailureModeDialog';
import { useFailureModes, useRefreshFailureModes, type FailureModeItem } from './reliability';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const ACTIONS_WIDTH = 90;

type Row = FailureModeItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'deactivate'; item: FailureModeItem } | null;

/** The ways of breaking. A technician chooses one of them when a downtime is recorded or ended. */
export default function FailureModesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const { data, error } = useFailureModes({ ...address, search: useDebounced(address.search) });
  const refresh = useRefreshFailureModes();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: FailureModeItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/failure-modes/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/failure-modes/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  const canManage = isAllowed(account, 'ManageCategories');
  const closing = open?.what === 'deactivate' ? open.item : null;
  return (
    <Page
      title={t('failureModes.title')}
      actions={canManage && <Button label={t('failureModes.add')} variant="primary" onClick={() => setOpen({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      <ListFrame
        address={address}
        searchLabel={t('failureModes.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('failureModes.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('failureModes.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('failureModes.mode'),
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
                  items={[{ label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', item }) }]}
                  onActivate={() => state.mutate(item)}
                  onDeactivate={() => setOpen({ what: 'deactivate', item })}
                />
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && (
        <FailureModeDialog mode={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={close}
        title={t('departments.deactivateTitle', { name: closing?.name ?? '' })}
        description={t('failureModes.question')}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
