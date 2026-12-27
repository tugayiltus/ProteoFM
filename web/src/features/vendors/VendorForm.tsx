import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { AssetsField, ChoicesField, PartsField } from './LinkFields';
import { joined, listOf } from './choices';
import { VENDOR_KINDS, type VendorDetails, type VendorValues } from './vendors';

type NamedReference = components['schemas']['NamedReference'];

const orNull = (text: string) => text.trim() || null;
const idsOf = (records: readonly NamedReference[] | undefined) => joined((records ?? []).map(({ id }) => id));
const entriesOf = (records: readonly NamedReference[] | undefined) => (records ?? []).map(({ id, name }) => ({ id, label: name }));

/** What is known about a vendor, and where and for what it works. */
export function VendorForm({ edited, onSave, onReload }: {
  edited?: VendorDetails; onSave: (values: VendorValues) => Promise<unknown>; onReload?: () => void;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const tree = useLocationTree();
  const categories = useAllRequestCategories();
  const form = useForm({
    initial: {
      kind: edited?.kind ?? 'Service',
      name: edited?.name ?? '',
      externalCode: edited?.externalCode ?? '',
      serviceArea: edited?.serviceArea ?? '',
      website: edited?.website ?? '',
      address: edited?.address ?? '',
      contactName: edited?.contactName ?? '',
      contactEmail: edited?.contactEmail ?? '',
      contactPhone: edited?.contactPhone ?? '',
      facilityIds: idsOf(edited?.sites),
      categoryIds: idsOf(edited?.categories),
      partIds: idsOf(edited?.parts),
      assetIds: idsOf(edited?.assets),
    },
    required: ['kind', 'name', 'facilityIds'],
    submit: (values) => onSave({
      kind: oneOf(VENDOR_KINDS, values.kind) ?? 'Service',
      name: values.name.trim(),
      externalCode: orNull(values.externalCode),
      serviceArea: orNull(values.serviceArea),
      website: orNull(values.website),
      address: orNull(values.address),
      contactName: orNull(values.contactName),
      contactEmail: orNull(values.contactEmail),
      contactPhone: orNull(values.contactPhone),
      facilityIds: listOf(values.facilityIds),
      categoryIds: listOf(values.categoryIds),
      partIds: listOf(values.partIds),
      assetIds: listOf(values.assetIds),
    }),
  });
  // What the vendor has already stays a choice, also when it went out of use later.
  const sites = (tree.data ?? []).filter(({ id, kind, isActive }) => (
    kind === 'Facility' && (isActive || edited?.sites.some((site) => site.id === id)) && isAllowedIn(account, 'ManageVendors', id)
  ));
  const services = (categories.data ?? []).filter(({ id, isActive }) => isActive || edited?.categories.some((category) => category.id === id));
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={tree.error ?? categories.error} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('vendors.vendor')}>
            <TextInput {...form.field('name')} label={t('locations.name')} />
            <Selector
              {...form.field('kind')}
              label={t('vendors.kind')}
              options={VENDOR_KINDS.map((value) => ({ value, label: t(`vendors.kinds.${value}`) }))}
            />
            <TextInput {...form.field('externalCode')} label={t('vendors.externalCode')} description={t('vendors.externalCodeHelp')} />
            <TextInput {...form.field('website')} label={t('vendors.website')} description={t('vendors.websiteHelp')} type="url" />
            <TextArea {...form.field('address')} label={t('vendors.address')} />
          </SettingsGroup>
          <SettingsGroup title={t('vendors.contact')} help={t('vendors.contactHelp')}>
            <TextInput {...form.field('contactName')} label={t('vendors.contactName')} />
            <TextInput {...form.field('contactEmail')} label={t('vendors.contactEmail')} type="email" />
            <TextInput {...form.field('contactPhone')} label={t('vendors.contactPhone')} type="tel" />
          </SettingsGroup>
          <SettingsGroup title={t('vendors.coverage')} help={t('vendors.coverageHelp')}>
            <ChoicesField
              label={t('vendors.sites')}
              placeholder={t('members.choose')}
              options={sites.map((site) => namedOption(t, site))}
              field={form.field('facilityIds')}
            />
            <ChoicesField
              label={t('vendors.services')}
              description={t('vendors.servicesHelp')}
              placeholder={t('vendors.everyService')}
              options={services.map(({ id, name }) => ({ value: id, label: name }))}
              field={form.field('categoryIds')}
            />
            <TextArea {...form.field('serviceArea')} label={t('vendors.serviceArea')} description={t('vendors.serviceAreaHelp')} />
          </SettingsGroup>
          <SettingsGroup title={t('vendors.links')} help={t('vendors.linksHelp')}>
            <PartsField first={entriesOf(edited?.parts)} field={form.field('partIds')} />
            <AssetsField first={entriesOf(edited?.assets)} field={form.field('assetIds')} />
          </SettingsGroup>
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}
