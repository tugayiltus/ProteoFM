import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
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

interface Props {
  finding: FindingDetails;
  /** Judges the correction, or opens a closed finding again. */
  kind: 'verify' | 'reopen';
  onClose: () => void;
}

/** The decision of a second person, always with a reason. */
export function VerdictDialog({ finding: { id, item, version: shownVersion }, kind, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshFindings();
  const send = useSendFinding();
  const [version] = useState(shownVersion);
  const isVerification = kind === 'verify';
  const form = useForm({
    // Nothing is chosen at first, so that nobody confirms a correction by mistake.
    initial: { verdict: '', reason: '' },
    required: isVerification ? ['verdict', 'reason'] : ['reason'],
    submit: async ({ verdict, reason }) => {
      const params = { path: { orgId, id } };
      if (isVerification) {
        const body = { version, passed: verdict === 'passed', reason: reason.trim() };
        await send([orgId, id, 'verify', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/findings/{id}/verify', { params, body, headers }))
        ));
      } else {
        const body = { version, reason: reason.trim() };
        await send([orgId, id, 'reopen', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/findings/{id}/reopen', { params, body, headers }))
        ));
      }

      onClose();
    },
  });
  const title = t(`findings.${kind}`);
  const { value: verdict, status: verdictStatus } = form.field('verdict');
  return (
    <EditDialog
      title={title}
      subtitle={item.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={isVerification ? t('findings.saveVerdict') : title}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {isVerification && (
            <RadioList
              label={t('findings.verdict')}
              value={verdict}
              onChange={(value) => form.set('verdict', value)}
              isRequired
              {...(verdictStatus && { status: verdictStatus })}
            >
              <RadioListItem value="passed" label={t('findings.outcome.Passed')} />
              <RadioListItem value="failed" label={t('findings.outcome.Failed')} />
            </RadioList>
          )}
          <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('findings.reasonHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
