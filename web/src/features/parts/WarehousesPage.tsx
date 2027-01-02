import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { WarehouseDialog } from './WarehousePlaceDialogs';
import { PROPOSALS_ADDRESS, SLOW_ADDRESS, useWarehouses, warehouseAddress, WINDOW_NEEDS_ADDRESS, type WarehouseItem } from './parts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const SITE_WIDTH = 160;

/** The stores of the sites that the person may see. */
export default function WarehousesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.id('site');
  const { data, error } = useWarehouses(site, address.state && address.state === 'active', address.page);
  const { data: tree, error: treeError } = useLocationTree();
  const [isAdding, setIsAdding] = useState(false);
  return (
    <Page
      title={t('warehouses.title')}
      actions={(
        <HStack gap={3} vAlign="center" wrap="wrap">
          {isAllowedSomewhere(account, 'ManageParts') && (
            <Button label={t('warehouses.add')} variant="primary" onClick={() => setIsAdding(true)} />
          )}
          <MoreActions
            items={[
              { label: t('proposals.title'), href: PROPOSALS_ADDRESS },
              { label: t('slow.title'), href: SLOW_ADDRESS },
              { label: t('windowNeeds.title'), href: WINDOW_NEEDS_ADDRESS },
            ]}
          />
        </HStack>
      )}
    >
      <ListFrame
        address={address}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('assets.active'), inactive: t('assets.inactive') } }}
        filters={(
          <Selector
            label={t('members.site')}
            value={site}
            placeholder={t('members.anySite')}
            options={(tree ?? []).filter(({ kind }) => kind === 'Facility').map((item) => namedOption(t, item))}
            onChange={(value) => address.change('site', value)}
            hasClear
            hasSearch
          />
        )}
        none={t('warehouses.none')}
        error={error ?? (isPassing(treeError) ? treeError : null)}
        data={data}
      >
        <RecordTable<WarehouseItem & Record<string, unknown>>
          aria-label={t('warehouses.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('warehouses.warehouse'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name, code, isActive }) => (
                <VStack gap={0}>
                  <Link href={warehouseAddress(id)}>{name}</Link>
                  <Text color="secondary">{code}</Text>
                  {!isActive && <HStack><Badge label={t('assets.inactive')} /></HStack>}
                </VStack>
              ),
            },
            { key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: SITE_WIDTH }) },
          ]}
        />
      </ListFrame>
      {isAdding && <WarehouseDialog warehouse={null} onClose={() => setIsAdding(false)} />}
    </Page>
  );
}
