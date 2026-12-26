import { useQueries, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, readAll, unwrap } from '../../api/client';
import { assetEntry, assetRoot, useOrgId, type Entry } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useLocationTree } from '../locations/locations';
import type { PersonItem } from '../members/PeoplePicker';
import { useAllDepartments } from '../requestCatalog/catalog';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import type { Rule } from './routing';

/** Everything that rules can name. A rule has only ids, so the names are read beside them. */
export function useRoutingNames(rules: readonly Rule[]) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data: tree, error: treeError } = useLocationTree();
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const { data: departments, error: departmentsError } = useAllDepartments();
  const { data: services, error: servicesError } = useQuery({
    queryKey: ['orgs', orgId, 'request-definitions', 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/request-definitions', { params: { path: { orgId }, query }, signal }))
    )),
  });
  const { data: teams, error: teamsError } = useQuery({
    queryKey: ['orgs', orgId, 'teams', 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query }, signal }))
    )),
  });
  const { data: members, error: membersError } = useQuery({
    queryKey: ['orgs', orgId, 'members', 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/members', { params: { path: { orgId }, query }, signal }))
    )),
  });
  const assetIds = [...new Set(rules.flatMap(({ conditions: { assetId } }) => assetId ?? []))];
  const assets = useQueries({
    queries: assetIds.map((id) => ({
      queryKey: [...assetRoot(orgId), 'one', id],
      queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}', { params: { path: { orgId, id } } })),
    })),
    // An asset that cannot be read is null, and one that is still on its way is missing.
    combine: (results) => new Map(results.map(({ data, isError }, index) => [assetIds[index], data ?? (isError ? null : undefined)])),
  });
  const people = members?.map(({ id, displayName, isActive }): PersonItem => ({ id, name: displayName, isActive }));
  const entriesOf = <T extends { id: string }>(items: readonly T[] | undefined, labelOf: (item: T) => string) => (
    items?.map((item): Entry => ({ id: item.id, label: labelOf(item) }))
  );
  const asset = (id: string) => {
    const found = assets.get(id);
    return found === undefined ? undefined : found && assetEntry(t, found);
  };
  return {
    /** Why some names or choices are missing. */
    error: treeError ?? categoriesError ?? departmentsError ?? servicesError ?? teamsError ?? membersError,
    facilities: entriesOf(tree?.filter(({ kind }) => kind === 'Facility'), ({ name }) => name),
    categories: entriesOf(categories, ({ name }) => name),
    departments: entriesOf(departments, ({ path, name }) => fullName(path, name)),
    services,
    serviceEntries: entriesOf(services, ({ title }) => title),
    teams: entriesOf(teams, ({ name }) => name),
    people,
    personEntries: entriesOf(people, ({ name }) => name),
    asset,
    facilityOfAsset: (id: string) => assets.get(id)?.facilityId,
  };
}

export type RoutingNames = ReturnType<typeof useRoutingNames>;
