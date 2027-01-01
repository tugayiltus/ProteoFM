import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { MAX_TEXT, useRefreshDataRequests, type DataRequest } from './personalData';

interface Props { item: DataRequest; isApproval: boolean; onDecided: () => void; onClose: () => void }

/** Approves or rejects one request with a reason, after telling what the decision does. */
export function DecideDialog({ item, isApproval, onDecided, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshDataRequests();
  const formId = useId();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { reason: reason.trim(), version: item.version };
      await sendOnce([item.id, isApproval, body], (headers) => {
        const request = { params: { path: { orgId, id: item.id } }, body, headers };
        return isApproval
          ? unwrap(api.POST('/api/v1/orgs/{orgId}/personal-data-requests/{id}/approve', request))
          : unwrap(api.POST('/api/v1/orgs/{orgId}/personal-data-requests/{id}/reject', request));
      });
      await refresh();
      onDecided();
    },
  });
  const action = t(isApproval ? 'personalData.approve' : 'personalData.reject');
  const effect = item.kind === 'Correction' ? 'correctionEffect' : item.isMember ? 'laterEffect' : 'deletionEffect';
  return (
    <EditDialog
      title={action}
      subtitle={item.displayName}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={action}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('personalData.request')}>{t(`personalData.${item.kind}`)}</MetadataListItem>
        <MetadataListItem label={t('personalData.confirmation')}>
          {t(item.confirmation === 'ProviderSignIn' ? 'personalData.byProvider' : 'personalData.byAccount')}
        </MetadataListItem>
        {item.details && <MetadataListItem label={t('personalData.details')}>{item.details}</MetadataListItem>}
      </MetadataList>
      <Text>{t(isApproval ? `personalData.${effect}` : 'personalData.rejectEffect')}</Text>
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('personalData.reason')} description={t('personalData.reasonHelp')} maxLength={MAX_TEXT} />
      </form>
    </EditDialog>
  );
}
