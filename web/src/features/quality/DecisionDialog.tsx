import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshHolds, useSendHold } from './holds';

interface Props {
  id: string;
  batch: string;
  /** Without the confirmed isolation the batch can only be rejected. */
  isIsolated: boolean;
  onClose: () => void;
}

/** The one decision about a batch, always with a reason. Nothing else ends a hold. */
export function DecisionDialog({ id, batch, isIsolated, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshHolds();
  const send = useSendHold();
  const form = useForm({
    // Nothing is chosen at first, so that nobody releases a batch by mistake.
    initial: { outcome: '', reason: '' },
    required: ['outcome', 'reason'],
    submit: async ({ outcome, reason }) => {
      const body = { outcome: outcome === 'Released' ? 'Released' as const : 'Rejected' as const, reason: reason.trim() };
      await send([orgId, id, 'decide', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/quality-holds/{id}/decide', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  const { value: outcome, status } = form.field('outcome');
  return (
    <EditDialog
      title={t('qualityHolds.decide')}
      subtitle={batch}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('qualityHolds.saveDecision')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList
            label={t('qualityHolds.decision')}
            description={t('qualityHolds.decisionHelp')}
            value={outcome}
            onChange={(value) => form.set('outcome', value)}
            isRequired
            {...(status && { status })}
          >
            <RadioListItem
              value="Released"
              label={t('qualityHolds.release')}
              isDisabled={!isIsolated}
              {...(!isIsolated && { description: t('problem.quality_hold_not_isolated') })}
            />
            <RadioListItem value="Rejected" label={t('qualityHolds.reject')} />
          </RadioList>
          <TextArea {...form.field('reason')} label={t('approvals.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
