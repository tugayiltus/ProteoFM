import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshResultLinks, type CreatedResultLink } from './results';

/** The server takes 1 to 90 days. There is no link without an end. */
const DAYS = [1, 7, 30, 90];
const USUAL_DAYS = '7';

interface Props {
  inspectionId: string;
  onCreated: (created: CreatedResultLink) => void;
  onClose: () => void;
}

/** A link for one named person. */
export function NewResultLinkDialog({ inspectionId, onCreated, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshResultLinks();
  const formId = useId();
  const form = useForm({
    initial: { recipientName: '', recipientEmail: '', validDays: USUAL_DAYS },
    required: ['recipientName', 'recipientEmail', 'validDays'],
    submit: async ({ recipientName, recipientEmail, validDays }) => {
      onCreated(await unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/result-links', {
        params: { path: { orgId, id: inspectionId } },
        body: { recipientName: recipientName.trim(), recipientEmail: recipientEmail.trim(), validDays: Number(validDays) },
      })));
      await refresh();
    },
  });
  return (
    <EditDialog
      title={t('resultLinks.add')}
      subtitle={t('resultLinks.addHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('resultLinks.create')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('recipientName')} label={t('resultLinks.recipient')} />
          <TextInput {...form.field('recipientEmail')} label={t('field.email')} type="email" description={t('resultLinks.emailHelp')} />
          <Selector
            {...form.field('validDays')}
            label={t('guests.validity')}
            options={DAYS.map((count) => ({ value: String(count), label: t('guests.days', { count }) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
