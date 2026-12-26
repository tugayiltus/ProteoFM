import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { proportional, Table, useTableTreeData, useTableTreeState } from '@astryxdesign/core/Table';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { isAllowed } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { useSignedIn } from '../../shell/useSignedIn';
import { locationAddress, NEW, useLocationTree, type LocationItem } from './locations';

/** The narrowest columns, in pixels: the name of an area four levels down stays readable on a phone. */
const NAME_WIDTH = 240;
const SHORT_WIDTH = 90;

type LocationRow = LocationItem & { children: LocationRow[] };

/** The locations below each other. One stays when it matches the search, or when something below it does. */
function toRows(items: readonly LocationItem[], isWanted: (item: LocationItem) => boolean): LocationRow[] {
  const below = new Map<string | null, LocationItem[]>();
  for (const item of items) {
    const siblings = below.get(item.parentId);
    if (siblings) {
      siblings.push(item);
    } else {
      below.set(item.parentId, [item]);
    }
  }

  const rows = (parentId: string | null): LocationRow[] => (below.get(parentId) ?? [])
    .map((item) => ({ ...item, children: rows(item.id) }))
    .filter((row) => row.children.length > 0 || isWanted(row));
  return rows(null);
}

function LocationTable({ rows, openIds }: { rows: LocationRow[]; openIds: string[] }) {
  const { t } = useTranslation();
  const { visibleData, treeConfig } = useTableTreeState({ data: rows, idKey: 'id', defaultExpandedIds: openIds });
  const tree = useTableTreeData({ ...treeConfig, getRowLabel: ({ name }) => name });
  return (
    <Table
      aria-label={t('locations.title')}
      data={visibleData}
      idKey="id"
      plugins={{ tree }}
      columns={[
        {
          key: 'name',
          header: t('locations.name'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name, isActive, isSample }) => (
            <>
              <Link href={locationAddress(id)}>{name}</Link>
              {isSample && <> <SampleMark /></>}
              {!isActive && <> <Badge label={t('locations.inactive')} /></>}
            </>
          ),
        },
        { key: 'code', header: t('locations.code'), width: proportional(1, { minWidth: SHORT_WIDTH }) },
        {
          key: 'kind',
          header: t('locations.kind'),
          width: proportional(1, { minWidth: SHORT_WIDTH }),
          renderCell: ({ kind }) => t(`locations.${kind}`),
        },
      ]}
    />
  );
}

function LocationTree({ items, search }: { items: LocationItem[]; search: string }) {
  const { t, i18n } = useTranslation();
  const lower = (text: string) => text.toLocaleLowerCase(i18n.language);
  const wanted = lower(search.trim());
  const rows = toRows(items, ({ name, code }) => lower(`${name}\n${code}`).includes(wanted));
  if (rows.length === 0) {
    return <EmptyState title={t(items.length > 0 ? 'locations.noMatch' : 'locations.none')} />;
  }

  // A new search opens the way to every hit. Without a search only the sites are open.
  const openIds = (wanted === '' ? rows : items).map(({ id }) => id);
  return <LocationTable key={wanted} rows={rows} openIds={openIds} />;
}

/** All sites, buildings, floors and areas that this person can see. The search stands in the address. */
export default function LocationsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [address, setAddress] = useSearchParams();
  const [search, setSearch] = useState(address.get('search') ?? '');
  const { data: items, error } = useLocationTree();
  const change = (text: string) => {
    setSearch(text);
    void setAddress(text === '' ? {} : { search: text }, { replace: true });
  };
  return (
    <Page
      title={t('locations.title')}
      actions={isAllowed(account, 'ManageLocations') && <Button label={t('locations.add')} variant="primary" href={locationAddress(NEW)} />}
    >
      <ProblemBanner error={error} />
      <TextInput type="search" label={t('locations.search')} value={search} onChange={change} startIcon="search" hasClear />
      {items && <LocationTree items={items} search={search} />}
      {!items && !error && <Spinner label={t('common.loading')} />}
    </Page>
  );
}
