import { Badge } from '@astryxdesign/core/Badge';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { useDebounced } from '../../shell/useDebounced';
import { useLocationTree } from '../locations/locations';
import { ROLES, useMemberFilter, useMembers, type Grant, type MemberItem } from './members';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const PERSON_WIDTH = 220;
const ROLES_WIDTH = 220;
const ACTIONS_WIDTH = 150;

type MemberRow = MemberItem & Record<string, unknown>;

/** One line for each role with the sites where it holds. */
function RoleLines({ grants, siteName }: { grants: readonly Grant[]; siteName: (id: string) => string }) {
  const { t, i18n } = useTranslation();
  if (grants.length === 0) {
    return <Text color="secondary">{t('members.noRoles')}</Text>;
  }

  const list = new Intl.ListFormat(i18n.language, { type: 'unit' });
  return (
    <VStack gap={0}>
      {ROLES.filter((role) => grants.some((grant) => grant.role === role)).map((role) => {
        const sites = grants.flatMap((grant) => (grant.role === role && grant.facilityId !== null ? [siteName(grant.facilityId)] : []));
        const name = t(`members.${role}`);
        return <Text key={role}>{sites.length > 0 ? `${name}: ${list.format(sites)}` : name}</Text>;
      })}
    </VStack>
  );
}

/** The members with filters and pages. Each page of the administration adds its own actions to the rows. */
export function MemberList({ label, renderActions }: { label: string; renderActions: (member: MemberItem) => ReactNode }) {
  const { t } = useTranslation();
  const { address, filter } = useMemberFilter();
  const settled = useDebounced(filter.search);
  const { data, error } = useMembers({ ...filter, search: settled });
  const { data: locations } = useLocationTree();
  const sites = (locations ?? []).filter(({ kind }) => kind === 'Facility');
  const siteName = (id: string) => sites.find((site) => site.id === id)?.name ?? '…';
  return (
    <ListFrame
      address={address}
      searchLabel={t('members.search')}
      state={{ label: t('members.state'), any: t('members.anyState'), names: { active: t('members.active'), inactive: t('members.inactive') } }}
      filters={(
        <>
          <Selector
            label={t('members.role')}
            value={filter.role}
            placeholder={t('members.anyRole')}
            options={ROLES.map((role) => ({ value: role, label: t(`members.${role}`) }))}
            onChange={(value) => address.change('role', value)}
            hasClear
          />
          <Selector
            label={t('members.site')}
            value={filter.site}
            placeholder={t('members.anySite')}
            options={sites.map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => address.change('site', value)}
            hasClear
            hasSearch
          />
        </>
      )}
      none={t('members.none')}
      error={error}
      data={data}
    >
      <Table<MemberRow>
        aria-label={label}
        data={data?.items ?? []}
        idKey="id"
        columns={[
          {
            key: 'displayName',
            header: t('members.person'),
            width: proportional(2, { minWidth: PERSON_WIDTH }),
            renderCell: ({ displayName, email, isActive, isEmergencyAdmin }) => (
              <VStack gap={0}>
                <Text weight="semibold">{displayName}</Text>
                <Text color="secondary">{email}</Text>
                {!isActive && <HStack><Badge label={t('members.inactive')} /></HStack>}
                {isEmergencyAdmin && <HStack><Badge label={t('members.emergency')} /></HStack>}
              </VStack>
            ),
          },
          {
            key: 'grants',
            header: t('members.roles'),
            width: proportional(2, { minWidth: ROLES_WIDTH }),
            renderCell: ({ grants }) => <RoleLines grants={grants} siteName={siteName} />,
          },
          {
            key: 'actions',
            header: t('members.actions'),
            width: proportional(1, { minWidth: ACTIONS_WIDTH }),
            renderCell: renderActions,
          },
        ]}
      />
    </ListFrame>
  );
}
