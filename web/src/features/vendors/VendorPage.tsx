import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import type { components } from '../../api/schema';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, oneOf } from '../assets/assets';
import { partAddress } from '../parts/parts';
import { NextStep } from './NextStep';
import { VendorAccesses } from './VendorAccesses';
import { VendorContracts } from './VendorContracts';
import { VendorDocuments } from './VendorDocuments';
import { VendorFigures } from './VendorFigures';
import { VendorJobs } from './VendorJobs';
import { editVendorAddress, useVendor, useVendorChanges, type VendorDetails } from './vendors';

type NamedReference = components['schemas']['NamedReference'];

const TABS = ['details', 'contracts', 'documents', 'access', 'jobs'] as const;

/** The names in one value, each as a link where the person may open the record. */
function Names({ records, none, addressOf }: { records: NamedReference[]; none: string; addressOf?: ((id: string) => string) | false }) {
  return records.length === 0 ? <Text>{none}</Text> : (
    <VStack gap={1}>
      {records.map(({ id, name }) => (addressOf ? <Link key={id} href={addressOf(id)}>{name}</Link> : <Text key={id}>{name}</Text>))}
    </VStack>
  );
}

function Details({ vendor }: { vendor: VendorDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { clearContact } = useVendorChanges();
  const { website } = vendor;
  const hasContact = Boolean(vendor.contactName ?? vendor.contactEmail ?? vendor.contactPhone);
  return (
    <DetailColumns
      facts={(
        <>
          <SettingsGroup title={t('vendors.vendor')}>
            <MetadataList label={HALF_FOR_LABELS}>
              <MetadataListItem label={t('vendors.kind')}>{t(`vendors.kinds.${vendor.kind}`)}</MetadataListItem>
              <MetadataListItem label={t('vendors.externalCode')}>{vendor.externalCode ?? '–'}</MetadataListItem>
              <MetadataListItem label={t('vendors.website')}>
                {website
                  ? <Link href={website} isExternalLink referrerPolicy="no-referrer" style={{ overflowWrap: 'anywhere' }}>{website}</Link>
                  : '–'}
              </MetadataListItem>
              <MetadataListItem label={t('vendors.address')}>{vendor.address ?? '–'}</MetadataListItem>
            </MetadataList>
          </SettingsGroup>
          <SettingsGroup title={t('vendors.contact')}>
            <MetadataList label={HALF_FOR_LABELS}>
              <MetadataListItem label={t('vendors.contactName')}>{vendor.contactName ?? '–'}</MetadataListItem>
              <MetadataListItem label={t('vendors.contactEmail')}>{vendor.contactEmail ?? '–'}</MetadataListItem>
              <MetadataListItem label={t('vendors.contactPhone')}>{vendor.contactPhone ?? '–'}</MetadataListItem>
            </MetadataList>
            {hasContact && isAllowed(account, 'ManagePersonalData') && (
              <HStack>
                <ConfirmButton
                  label={t('vendors.clearContact')}
                  question={t('vendors.clearContactHelp')}
                  onConfirm={() => clearContact(vendor.id, { version: vendor.version })}
                  isRepeatable
                />
              </HStack>
            )}
          </SettingsGroup>
        </>
      )}
    >
      <VendorFigures id={vendor.id} />
      <SettingsGroup title={t('vendors.coverage')}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('vendors.sites')}><Names records={vendor.sites} none="–" /></MetadataListItem>
          <MetadataListItem label={t('vendors.services')}><Names records={vendor.categories} none={t('vendors.everyService')} /></MetadataListItem>
          <MetadataListItem label={t('vendors.serviceArea')}>{vendor.serviceArea ?? '–'}</MetadataListItem>
        </MetadataList>
      </SettingsGroup>
      <SettingsGroup title={t('vendors.links')}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('vendors.parts')}>
            <Names records={vendor.parts} none="–" addressOf={isAllowedSomewhere(account, 'ViewStock') && partAddress} />
          </MetadataListItem>
          <MetadataListItem label={t('vendors.assets')}>
            <Names records={vendor.assets} none="–" addressOf={isAllowedSomewhere(account, 'ViewAssets') && assetAddress} />
          </MetadataListItem>
        </MetadataList>
      </SettingsGroup>
    </DetailColumns>
  );
}

function Actions({ vendor: { id, isActive, version } }: { vendor: VendorDetails }) {
  const { t } = useTranslation();
  const { activate, deactivate } = useVendorChanges();
  const activation = useMutation({ mutationFn: () => activate(id, { version }) });
  return (
    <HStack gap={2} wrap="wrap">
      <ProblemBanner error={activation.error} />
      <Unconfirmed error={activation.error} />
      <Button label={t('departments.edit')} href={editVendorAddress(id)} />
      {isActive
        ? (
          <ConfirmButton
            label={t('locations.deactivate')}
            question={t('vendors.deactivateHelp')}
            onConfirm={() => deactivate(id, { version })}
            isRepeatable
          />
        )
        : <Button label={t('locations.activate')} isLoading={activation.isPending} onClick={() => activation.mutate()} />}
    </HStack>
  );
}

/** One vendor: what it does, how well it does it, its contracts and papers, and its people. */
export default function VendorPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const panelId = useId();
  const { data, error } = useVendor(id);
  const tab = oneOf(TABS, address.text('tab')) ?? 'details';
  return (
    <Page title={data?.name ?? t('vendors.vendor')} actions={data?.canEdit && <Actions vendor={data} />}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          {!data.isActive && <HStack><Badge label={t('assets.inactive')} /></HStack>}
          {data.isActive && data.canEdit && <NextStep vendor={data} onOpen={(value) => address.changeAll({ tab: value })} />}
          <TabList role="tablist" aria-label={t('vendors.sections')} value={tab} onChange={(value) => address.changeAll({ tab: value })} hasDivider>
            {TABS.map((value) => <Tab key={value} value={value} label={t(`vendors.tabs.${value}`)} panelId={panelId} />)}
          </TabList>
          <VStack id={panelId} role="tabpanel" aria-label={t(`vendors.tabs.${tab}`)}>
            {tab === 'details' && <Details vendor={data} />}
            {tab === 'contracts' && <VendorContracts vendor={data} />}
            {tab === 'documents' && <VendorDocuments vendor={data} />}
            {tab === 'access' && <VendorAccesses vendor={data} />}
            {tab === 'jobs' && <VendorJobs id={id} />}
          </VStack>
        </>
      )}
    </Page>
  );
}
