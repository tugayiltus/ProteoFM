import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDebounced } from '../../shell/useDebounced';
import { useLocationTree } from '../locations/locations';
import { PAGE_SIZE, ROLES, useMemberFilter, useMembers, type Grant, type MemberItem } from './members';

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
  const { filter, change } = useMemberFilter();
  const [search, setSearch] = useState(filter.search);
  const settled = useDebounced(filter.search);
  const { data, error } = useMembers({ ...filter, search: settled });
  const { data: locations } = useLocationTree();
  const sites = (locations ?? []).filter(({ kind }) => kind === 'Facility');
  const siteName = (id: string) => sites.find((site) => site.id === id)?.name ?? '…';
  return (
    <VStack gap={6}>
      <ProblemBanner error={error} />
      <VStack gap={3}>
        <TextInput
          type="search"
          label={t('members.search')}
          value={search}
          onChange={(text) => {
            setSearch(text);
            void change('search', text);
          }}
          startIcon="search"
          hasClear
        />
        <HStack gap={3} wrap="wrap">
          <Selector
            label={t('members.role')}
            value={filter.role}
            placeholder={t('members.anyRole')}
            options={ROLES.map((role) => ({ value: role, label: t(`members.${role}`) }))}
            onChange={(value) => void change('role', value)}
            hasClear
          />
          <Selector
            label={t('members.site')}
            value={filter.site}
            placeholder={t('members.anySite')}
            options={sites.map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => void change('site', value)}
            hasClear
            hasSearch
          />
          <Selector
            label={t('members.state')}
            value={filter.state}
            placeholder={t('members.anyState')}
            options={(['active', 'inactive'] as const).map((state) => ({ value: state, label: t(`members.${state}`) }))}
            onChange={(value) => void change('state', value)}
            hasClear
          />
        </HStack>
      </VStack>
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t('members.none')} />}
      {data && data.items.length > 0 && (
        <Table<MemberRow>
          aria-label={label}
          data={data.items}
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
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={filter.page} onChange={(page) => void change('page', String(page))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
