import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useLocationTree } from '../locations/locations';
import { CriticalitySign, StatusSign } from './AssetSigns';
import { CategoryFilter } from './CategoryFilter';
import { assetAddress, CRITICALITIES, oneOf, placeName, STATUSES, useAssets, type AssetItem } from './assets';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const PLACE_WIDTH = 144;
const SHORT_WIDTH = 130;

/** Assets below each other, with a link to each card. */
export function AssetTable({ label, items }: { label: string; items: AssetItem[] }) {
  const { t } = useTranslation();
  return (
    <RecordTable<AssetItem & Record<string, unknown>>
      aria-label={label}
      data={items}
      idKey="id"
      columns={[
        {
          key: 'name',
          header: t('assets.asset'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name, code, isActive, isSample }) => (
            <VStack gap={0}>
              <Link href={assetAddress(id)}>{name}</Link>
              <Text color="secondary">{code}</Text>
              {(isSample || !isActive) && (
                <HStack gap={1} wrap="wrap">
                  {isSample && <SampleMark />}
                  {!isActive && <Badge label={t('assets.inactive')} />}
                </HStack>
              )}
            </VStack>
          ),
        },
        {
          key: 'path',
          header: t('assets.place'),
          width: proportional(2, { minWidth: PLACE_WIDTH }),
          renderCell: ({ path }) => <Text>{placeName(path)}</Text>,
        },
        { key: 'categoryName', header: t('categories.category'), width: proportional(1, { minWidth: SHORT_WIDTH }) },
        {
          key: 'operatingStatus',
          header: t('assets.operatingStatus'),
          width: proportional(1, { minWidth: SHORT_WIDTH }),
          renderCell: ({ operatingStatus }) => <StatusSign status={operatingStatus} />,
        },
        {
          key: 'criticality',
          header: t('assets.criticality'),
          width: proportional(1, { minWidth: SHORT_WIDTH }),
          renderCell: ({ criticality }) => <CriticalitySign criticality={criticality} />,
        },
      ]}
    />
  );
}

/** The assets with search, filters and pages that stand in the address. */
export function AssetList({ isCritical = false }: { isCritical?: boolean }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const category = address.text('category');
  const site = address.text('site');
  const status = oneOf(STATUSES, address.text('status'));
  const criticality = oneOf(CRITICALITIES, address.text('criticality'));
  const search = useDebounced(address.search);
  const { data, error } = useAssets({ search, category, site, status, criticality, state: address.state, page: address.page }, isCritical);
  const { data: tree = [], error: treeError } = useLocationTree();
  const sites = tree.filter(({ kind }) => kind === 'Facility');
  return (
    <ListFrame
      address={address}
      searchLabel={t('assets.search')}
      {...(!isCritical && {
        state: { label: t('locations.state'), any: t('members.anyState'), names: { active: t('assets.active'), inactive: t('assets.inactive') } },
      })}
      filters={(
        <>
          <CategoryFilter address={address} />
          <Selector
            label={t('members.site')}
            value={site}
            placeholder={t('members.anySite')}
            options={sites.map((item) => namedOption(t, item))}
            onChange={(value) => address.change('site', value)}
            hasClear
            hasSearch
          />
          <Selector
            label={t('assets.operatingStatus')}
            value={status}
            placeholder={t('members.anyState')}
            options={STATUSES.map((value) => ({ value, label: t(`assets.${value}`) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
          />
          {!isCritical && (
            <Selector
              label={t('assets.criticality')}
              value={criticality}
              placeholder={t('members.anyState')}
              options={CRITICALITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
              onChange={(value) => address.change('criticality', value)}
              hasClear
            />
          )}
        </>
      )}
      none={t('assets.none')}
      isNoneForFilters
      error={error ?? treeError}
      data={data}
    >
      <AssetTable label={t('assets.title')} items={data?.items ?? []} />
    </ListFrame>
  );
}
