import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import type { PersonItem } from '../members/PeoplePicker';
import { CandidatePicker } from './CandidatePicker';
import { useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

interface Props { workOrder: WorkOrderDetails; onSent: (count: number) => void; onClose: () => void }

/** Sends the PDF by mail to people who see the work. The list leaves out somebody without an address. */
export function PdfMailDialog({ workOrder: { id, title }, onSent, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const [people, setPeople] = useState<PersonItem[]>([]);
  const form = useForm({
    initial: { recipientIds: '' },
    required: ['recipientIds'],
    submit: async () => {
      const body = { recipientIds: people.map((person) => person.id) };
      await send([orgId, id, 'pdf', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/pdf/email', { params: { path: { orgId, id } }, body, headers }))
      ));
      onSent(people.length);
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('workPage.mailPdf')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workPage.sendPdf')}
      onSave={() => void form.send()}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <CandidatePicker
        workOrderId={id}
        purpose="pdf"
        label={t('workPage.recipients')}
        help={t('workPage.recipientsHelp')}
        chosen={people}
        onChange={(chosen) => {
          setPeople(chosen);
          form.set('recipientIds', chosen.map((person) => person.id).join(' '));
        }}
        status={form.field('recipientIds').status}
      />
    </EditDialog>
  );
}
