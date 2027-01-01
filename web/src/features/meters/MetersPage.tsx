import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption, sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { meterAddress, newMeterAddress, useMeters, type MeterItem } from './meters';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 150;

/** The meters of the assets that the person sees, the next reading first. */
export default function MetersPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.id('site');
  const asset = address.id('asset');
  const isOverdue = address.text('overdue') === 'yes';
  const { data, error } = useMeters({ search: useDebounced(address.search), site, asset, isOverdue, page: address.page });
  const { data: tree, error: treeError } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ViewAssets', id));
  return (
    <Page
      title={t('nav.meters')}
      actions={isAllowedSomewhere(account, 'ManageWorkOrders') && (
        <Button label={t('meters.new')} variant="primary" href={newMeterAddress(asset ?? undefined)} />
      )}
    >
      <ListFrame
        address={address}
        searchLabel={t('meters.search')}
        filters={(
          <>
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map((item) => namedOption(t, item))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
            <CheckboxInput
              label={t('meters.onlyOverdue')}
              value={isOverdue}
              onChange={(value) => address.change('overdue', value ? 'yes' : null)}
            />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
          </>
        )}
        none={t('meters.none')}
        error={error ?? treeError}
        data={data}
      >
        <RecordTable<MeterItem & Record<string, unknown>>
          aria-label={t('nav.meters')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name, isActive }) => (
                <HStack gap={1} wrap="wrap">
                  <Link href={meterAddress(id)}>{name}</Link>
                  {!isActive && <Badge label={t('locations.inactive')} />}
                </HStack>
              ),
            },
            {
              key: 'asset', header: t('requests.asset'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ asset: one }) => (
                <VStack gap={0}>
                  <Link href={assetAddress(one.id)}>{sampleName(t, one)}</Link>
                  <Text type="supporting" color="secondary">{one.code}</Text>
                </VStack>
              ),
            },
            {
              key: 'present', header: t('meters.present'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ present, unit }) => <Text>{present ? amount(present.value, unit) : t('meters.noReading')}</Text>,
            },
            {
              key: 'nextReadingAt', header: t('meters.next'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ nextReadingAt, isOverdue: isLate }) => (
                <HStack gap={1} wrap="wrap">
                  <Text>{dateTime(nextReadingAt)}</Text>
                  {isLate && <Badge variant="error" label={t('workMeasure.Overdue')} />}
                </HStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
