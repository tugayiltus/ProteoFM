import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { VendorDialog } from './VendorDialog';
import { useRefreshVendors, useVendorChanges, type VendorJobItem } from './vendors';

const SCORES = ['1', '2', '3', '4', '5'];

interface Props { job: VendorJobItem; onClose: () => void }

/** What a person writes about a job. The key is the name of the action. */
export type JobText = 'note' | 'serviceNote' | 'sendBack' | 'cancel';

export function JobTextDialog({ what, job, onClose }: Props & { what: JobText }) {
  const { t } = useTranslation();
  const { setNote, addServiceNote, sendBack, cancel } = useVendorChanges();
  const { id, version } = job;
  const send = {
    note: (text: string) => setNote(id, { note: text || null, version }),
    serviceNote: (text: string) => addServiceNote(id, { text }),
    sendBack: (reason: string) => sendBack(id, { reason, version }),
    cancel: (reason: string) => cancel(id, { reason, version }),
  }[what];
  // The server names the field as the body does.
  const name = ({ note: 'note', serviceNote: 'text', sendBack: 'reason', cancel: 'reason' } as const)[what];
  const label = ({ note: 'approvals.note', text: 'portal.text', reason: 'approvals.reason' } as const)[name];
  const form = useForm({
    initial: { note: '', text: '', reason: '', [name]: what === 'note' ? job.internalNote ?? '' : '' },
    required: what === 'note' ? [] : [name],
    submit: async (texts) => {
      await send((texts[name] ?? '').trim());
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t(`vendorJobs.${what}`)}
      subtitle={job.vendor.name}
      {...(what !== 'note' && { saveLabel: t(`vendorJobs.${what}`) })}
      isDestructive={what === 'cancel'}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <TextArea {...form.field(name)} label={t(label)} description={t(`vendorJobs.${what}Help`)} />
    </VendorDialog>
  );
}

/** Shows one file of the work to the vendor. No other file of the work is ever visible outside. */
export function ShareDialog({ job, files, onClose }: Props & { files: WorkOrderDetails['files'] }) {
  const { t } = useTranslation();
  const { shareFile } = useVendorChanges();
  const form = useForm({
    initial: { fileId: '' },
    required: ['fileId'],
    submit: async ({ fileId }) => {
      await shareFile(job.id, { fileId });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('vendorJobs.share')}
      subtitle={job.vendor.name}
      saveLabel={t('vendorJobs.share')}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <Selector
        {...form.field('fileId')}
        label={t('vendorJobs.file')}
        description={t('vendorJobs.shareHelp')}
        placeholder={t('common.choose')}
        options={files.map(({ id, name }) => ({ value: id, label: name }))}
      />
    </VendorDialog>
  );
}

/** Rates a finished job, once. */
export function RatingDialog({ job, onClose }: Props) {
  const { t } = useTranslation();
  const { rate } = useVendorChanges();
  const form = useForm({
    initial: { score: '', comment: '' },
    required: ['score'],
    submit: async ({ score, comment }) => {
      await rate(job.id, { score: Number(score), comment: comment.trim() || null });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('vendorJobs.rate')}
      subtitle={job.vendor.name}
      saveLabel={t('vendorJobs.rate')}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <Selector
        {...form.field('score')}
        label={t('vendors.rating')}
        description={t('vendorJobs.rateHelp')}
        placeholder={t('common.choose')}
        options={SCORES.map((value) => ({ value, label: value }))}
      />
      <TextArea {...form.field('comment')} label={t('vendorJobs.comment')} />
    </VendorDialog>
  );
}
