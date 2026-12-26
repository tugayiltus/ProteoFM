import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshFindings, useSendFinding, type FindingDetails } from './findings';

/** Hands the correction over to a second person. */
export function CorrectDialog({ finding: { id, item, version: shownVersion }, onClose }: { finding: FindingDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshFindings();
  const send = useSendFinding();
  const [version] = useState(shownVersion);
  const form = useForm({
    initial: { rootCause: '', correction: '', prevention: '' },
    required: ['rootCause', 'correction'],
    submit: async ({ rootCause, correction, prevention }) => {
      const body = { version, rootCause: rootCause.trim(), correction: correction.trim(), prevention: prevention.trim() || null };
      await send([orgId, id, 'correct', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/findings/{id}/correct', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('findings.correct')}
      subtitle={item.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('findings.handOver')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextArea {...form.field('rootCause')} label={t('findings.rootCause')} />
          <TextArea {...form.field('correction')} label={t('findings.correction')} description={t('findings.correctHelp')} />
          <TextArea {...form.field('prevention')} label={t('findings.prevention')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
