import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { Turned } from '../../shell/Turned';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { MembersDialog } from '../members/MembersDialog';
import { PeopleNames } from '../members/PeopleNames';
import { LeaderDialog } from './LeaderDialog';
import { TeamDialog } from './TeamDialog';
import { useRefreshTeams, useTeams, type TeamItem } from './teams';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const PEOPLE_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type TeamRow = TeamItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'members' | 'leader' | 'deactivate'; item: TeamItem } | null;

/** The teams of the sites that the person may see. */
export default function TeamsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const site = address.text('site');
  const { data, error } = useTeams({ ...address, site, search: useDebounced(address.search) });
  const { data: locations, error: locationsError } = useLocationTree();
  const refresh = useRefreshTeams();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: TeamItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/teams/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/teams/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  const sites = (locations ?? []).filter(({ kind }) => kind === 'Facility');
  const siteName = (id: string) => sites.find((item) => item.id === id)?.name ?? '…';
  const own = sites.filter(({ id, isActive }) => isActive && isAllowedIn(account, 'ManageTeams', id)).map((item) => namedOption(t, item));
  const canManage = data?.items.some(({ facilityId }) => isAllowedIn(account, 'ManageTeams', facilityId)) ?? false;
  const closing = open?.what === 'deactivate' ? open.item : null;
  return (
    <Page
      title={t('teams.title')}
      actions={own.length > 0 && <Button label={t('teams.add')} variant="primary" onClick={() => setOpen({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      <ListFrame
        address={address}
        searchLabel={t('teams.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('teams.active'), inactive: t('teams.inactive') } }}
        filters={(
          <Selector
            label={t('members.site')}
            value={site}
            placeholder={t('members.anySite')}
            options={sites.map((item) => namedOption(t, item))}
            onChange={(value) => address.change('site', value)}
            hasClear
            hasSearch
          />
        )}
        none={t('teams.none')}
        isNoneForFilters
        error={error ?? locationsError}
        data={data}
      >
        <RecordTable<TeamRow>
          aria-label={t('teams.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('teams.team'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ name, facilityId, isActive }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{siteName(facilityId)}</Text>
                  {!isActive && <HStack><Badge label={t('teams.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'leaderId',
              header: t('teams.leader'),
              width: proportional(1, { minWidth: PEOPLE_WIDTH }),
              renderCell: ({ leaderId, members }) => {
                const leader = members.find(({ id }) => id === leaderId);
                return leader ? <Text>{leader.name}</Text> : <Text color="secondary">{t('teams.noLeader')}</Text>;
              },
            },
            {
              key: 'members',
              header: t('people.members'),
              width: proportional(2, { minWidth: PEOPLE_WIDTH }),
              renderCell: ({ members }) => <PeopleNames people={members} />,
            },
            ...(canManage ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: TeamRow) => isAllowedIn(account, 'ManageTeams', item.facilityId) && (
                <RowMenu
                  name={item.name}
                  isActive={item.isActive}
                  items={[
                    { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', item }) },
                    { label: t('people.members'), onClick: () => setOpen({ what: 'members', item }) },
                    { label: t('teams.chooseLeader'), onClick: () => setOpen({ what: 'leader', item }) },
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
        <TeamDialog team={open.what === 'edit' ? open.item : null} sites={own} onClose={close} />
      )}
      {open?.what === 'leader' && <LeaderDialog team={open.item} onClose={close} />}
      {open?.what === 'members' && (
        <MembersDialog
          name={open.item.name}
          members={open.item.members}
          worksIn={open.item.facilityId}
          onSave={async (memberIds) => {
            await unwrap(api.PUT('/api/v1/orgs/{orgId}/teams/{id}/members', {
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
        description={t('teams.question')}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
