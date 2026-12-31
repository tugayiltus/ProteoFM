import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useMutation } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { LONGEST, limited } from '../procedures/textLimits';
import { isSourceChanged, newInsightAddress, subjectOfRun, useRefreshInsights, type InsightItem } from './insights';

interface Props { item: InsightItem; onClose: () => void }

/** The way on when the data behind a run is not the same any more. The old run stays as it is and can still be rejected. */
function StartAgain({ item, error }: { item: InsightItem; error: unknown }) {
  const { t } = useTranslation();
  return isSourceChanged(error)
    ? <HStack><Button label={t('insights.again')} href={newInsightAddress(subjectOfRun(item))} /></HStack>
    : null;
}

/** Closes a dialog. After an error the page is read again, because it may show something that is not so any more. */
function useClose(error: unknown, onClose: () => void) {
  const refresh = useRefreshInsights();
  return () => {
    if (error) {
      void refresh();
    }

    onClose();
  };
}

/** Changes the words of the note. What the machine wrote stays beside it. */
export function EditTextDialog({ item, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshInsights();
  const formId = useId();
  const [{ id, version, text }] = useState(item);
  const form = useForm({
    initial: { text: text ?? '' },
    required: ['text'],
    submit: async (values) => {
      const body = { version, text: values.text.trim() };
      await sendOnce([orgId, 'insight-text', id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/insights/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('insights.editText')} subtitle={t('insights.editTextHelp')} error={form.error} isUnsaved={form.isUnsaved} isSaving={form.isPending}
      form={formId} onReload={() => void refresh()} onClose={useClose(form.error, onClose)}
    >
      <StartAgain item={item} error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...limited(form.field('text'), LONGEST.description)} label={t('insights.noteText')} />
      </form>
    </EditDialog>
  );
}

/** Ends a run without a note. The reason stays with it. */
export function RejectInsightDialog({ item, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshInsights();
  const formId = useId();
  const [{ id, version }] = useState(item);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await sendOnce([orgId, 'insight-reject', id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/insights/{id}/reject', { params: { path: { orgId, id } }, headers, body }))
      ));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('insights.reject')} subtitle={t('insights.rejectHelp')} error={form.error} isUnsaved={form.isUnsaved} isSaving={form.isPending}
      saveLabel={t('insights.reject')} form={formId} onReload={() => void refresh()} onClose={useClose(form.error, onClose)}
    >
      <form id={formId} {...form.formProps}>
        <TextArea {...limited(form.field('reason'), LONGEST.note)} label={t('approvals.reason')} />
      </form>
    </EditDialog>
  );
}

/** Keeps the text as a note beside its source. It says first that nothing else happens. */
export function AcceptDialog({ item, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshInsights();
  const [{ id, version, text, language }] = useState(item);
  const accept = useMutation({
    mutationFn: async () => {
      const body = { version };
      await sendOnce([orgId, 'insight-accept', id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/insights/{id}/accept', { params: { path: { orgId, id } }, headers, body }))
      ));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('insights.accept')} subtitle={t('insights.acceptHelp')} error={accept.error} isUnsaved={false} isSaving={accept.isPending}
      saveLabel={t('insights.accept')} onSave={() => accept.mutate()} onReload={() => void refresh()} onClose={useClose(accept.error, onClose)}
    >
      <StartAgain item={item} error={accept.error} />
      <Text>{t('insights.noAction')}</Text>
      <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}><span lang={language}>{text}</span></Text>
    </EditDialog>
  );
}
