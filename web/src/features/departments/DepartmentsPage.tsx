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
import { MembersDialog } from '../members/MembersDialog';
import { PeopleNames } from '../members/PeopleNames';
import { DepartmentDialog } from './DepartmentDialog';
import { useDepartments, useRefreshDepartments, type DepartmentItem } from './departments';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const PEOPLE_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type DepartmentRow = DepartmentItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'members' | 'deactivate'; item: DepartmentItem } | null;

/** The departments in the order of their tree. */
export default function DepartmentsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const { data, error } = useDepartments({ ...address, search: useDebounced(address.search) });
  const refresh = useRefreshDepartments();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: DepartmentItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/departments/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/departments/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  // Departments belong to the whole organization, so a right in single sites is not enough.
  const canManage = isAllowed(account, 'ManageTeams');
  const hasMembers = data?.items.some(({ members }) => members !== null) ?? false;
  const closing = open?.what === 'deactivate' ? open.item : null;
  return (
    <Page
      title={t('departments.title')}
      actions={canManage && <Button label={t('departments.add')} variant="primary" onClick={() => setOpen({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      <ListFrame
        address={address}
        searchLabel={t('departments.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('departments.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<DepartmentRow>
          aria-label={t('departments.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('departments.department'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ path, name, code, isActive }) => (
                <VStack gap={0}>
                  {path.length > 0 && <Text color="secondary">{path.join(' › ')}</Text>}
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{code}</Text>
                  {!isActive && <HStack><Badge label={t('departments.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'manager',
              header: t('departments.manager'),
              width: proportional(1, { minWidth: PEOPLE_WIDTH }),
              renderCell: ({ manager }) => (manager ? <Text>{manager.name}</Text> : <Text color="secondary">{t('people.nobody')}</Text>),
            },
            ...(hasMembers ? [{
              key: 'members',
              header: t('people.members'),
              width: proportional(2, { minWidth: PEOPLE_WIDTH }),
              renderCell: ({ members }: DepartmentRow) => <PeopleNames people={members ?? []} />,
            }] : []),
            ...(canManage ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: DepartmentRow) => (
                <RowMenu
                  name={item.name}
                  isActive={item.isActive}
                  items={[
                    { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', item }) },
                    { label: t('people.members'), onClick: () => setOpen({ what: 'members', item }) },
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
        <DepartmentDialog department={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      {open?.what === 'members' && (
        <MembersDialog
          name={open.item.name}
          members={open.item.members ?? []}
          onSave={async (memberIds) => {
            await unwrap(api.PUT('/api/v1/orgs/{orgId}/departments/{id}/members', {
              params: { path: { orgId, id: open.item.id } }, body: { version: open.item.version, memberIds },
            }));
            await refresh();
          }}
          onReload={() => void refresh()}
          onClose={close}
        />
      )}
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={close}
        title={t('departments.deactivateTitle', { name: closing?.name ?? '' })}
        description={t('departments.question', { count: closing?.activeBelow ?? 0 })}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
