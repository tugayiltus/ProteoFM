import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { NEW_VENDOR_ADDRESS, todayIn, useVendors, vendorAddress, type VendorItem } from './vendors';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 160;

type Row = VendorItem & Record<string, unknown>;

/** The outside companies that work for the organization or deliver to it. */
export default function VendorsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { day, timeZone } = useDates();
  const { data, error } = useVendors({ search: useDebounced(address.search), isActive: address.state && address.state === 'active' }, address.page);
  const today = todayIn(timeZone);
  const endColumn = (key: 'nextDocumentEnd' | 'contractEndsOn', header: string) => ({
    key,
    header,
    width: proportional(1, { minWidth: TEXT_WIDTH }),
    renderCell: ({ [key]: end }: Row) => (
      <VStack gap={1}>
        <Text>{end === null ? '–' : day(end)}</Text>
        {end !== null && end < today && <HStack><Badge variant="error" label={t('vendors.over')} /></HStack>}
      </VStack>
    ),
  });
  return (
    <Page
      title={t('vendors.title')}
      actions={isAllowedSomewhere(account, 'ManageVendors') && <Button label={t('vendors.add')} variant="primary" href={NEW_VENDOR_ADDRESS} />}
    >
      <ListFrame
        address={address}
        searchLabel={t('vendors.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('assets.active'), inactive: t('assets.inactive') } }}
        none={t('vendors.none')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('vendors.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('vendors.vendor'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name, externalCode, isActive }) => (
                <VStack gap={1}>
                  <Link href={vendorAddress(id)}>{name}</Link>
                  {externalCode && <Text color="secondary">{externalCode}</Text>}
                  {!isActive && <HStack><Badge label={t('assets.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'kind',
              header: t('vendors.kind'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`vendors.kinds.${kind}`)}</Text>,
            },
            endColumn('nextDocumentEnd', t('vendors.nextDocumentEnd')),
            endColumn('contractEndsOn', t('vendors.contractEndsOn')),
          ]}
        />
      </ListFrame>
    </Page>
  );
}
