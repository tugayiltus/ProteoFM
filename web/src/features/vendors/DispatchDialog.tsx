import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { ChoicesField } from './LinkFields';
import { VendorDialog } from './VendorDialog';
import { listOf } from './choices';
import { useRefreshVendors, useVendorAccesses, useVendorChanges, useVendorContracts } from './vendors';

/** Gives a work to a vendor under one of its open contracts. Only the chosen people of the vendor see it. */
export function DispatchDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const orgId = useOrgId();
  const { dispatch } = useVendorChanges();
  const [vendor, setVendor] = useState<Entry | null>(null);
  const contracts = useVendorContracts(vendor?.id ?? '');
  const accesses = useVendorAccesses(vendor?.id ?? '');
  const open = (contracts.data ?? []).filter(({ isOpen }) => isOpen);
  const people = (accesses.data ?? []).filter(({ state }) => state !== 'Ended');
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), isActive: true, pageSize: LARGEST_ANSWER };
    return (await unwrap(api.GET('/api/v1/orgs/{orgId}/vendors', { params: { path: { orgId }, query } }))).items
      .map(({ id, name }): Entry => ({ id, label: name }));
  }, [orgId]);
  const form = useForm({
    initial: { vendorId: '', contractId: '', instructions: '', internalNote: '', accessIds: '' },
    required: ['vendorId', 'contractId', 'instructions'],
    submit: async (values) => {
      await dispatch(workOrder.id, {
        vendorId: values.vendorId,
        contractId: values.contractId,
        instructions: values.instructions.trim(),
        internalNote: values.internalNote.trim() || null,
        accessIds: listOf(values.accessIds),
      });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('vendorJobs.dispatch')}
      subtitle={workOrder.title}
      saveLabel={t('vendorJobs.dispatch')}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <RecordPicker
        label={t('vendors.vendor')}
        placeholder={t('common.choose')}
        none={t('vendors.none')}
        find={find}
        value={vendor}
        onChange={(chosen) => {
          setVendor(chosen);
          form.set('vendorId', chosen?.id ?? '');
          form.set('contractId', '');
          form.set('accessIds', '');
        }}
        status={form.field('vendorId').status}
        isRequired
      />
      <ProblemBanner error={contracts.error ?? accesses.error} />
      {contracts.data && open.length === 0 && <Text>{t('vendorJobs.noContract')}</Text>}
      <Selector
        {...form.field('contractId')}
        label={t('vendors.contract')}
        placeholder={t('common.choose')}
        isDisabled={open.length === 0}
        isLoading={contracts.isLoading}
        options={open.map(({ id, name, endsOn }) => ({ value: id, label: `${name} (${t('vendorJobs.until', { day: day(endsOn) })})` }))}
      />
      <TextArea {...form.field('instructions')} label={t('vendorJobs.instructions')} description={t('vendorJobs.instructionsHelp')} />
      <TextArea {...form.field('internalNote')} label={t('approvals.note')} description={t('vendorJobs.internalNoteHelp')} />
      <ChoicesField
        label={t('vendorJobs.people')}
        description={t('vendorJobs.peopleHelp')}
        placeholder={t('common.choose')}
        options={people.map(({ id, name, email }) => ({ value: id, label: name ?? email ?? '–' }))}
        field={form.field('accessIds')}
        isLoading={accesses.isLoading}
      />
    </VendorDialog>
  );
}
