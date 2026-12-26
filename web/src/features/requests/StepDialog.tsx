import { Banner } from '@astryxdesign/core/Banner';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { RequestFacts } from './RequestFacts';
import { requesterReads, useRefreshApprovals, type ApprovalItem, type ApprovalStep } from './approvals';

const STEP = '/api/v1/orgs/{orgId}/work-orders/{id}/approval-steps/{stepId}';
const SAVE_LABELS = { approve: 'approvals.approve', reject: 'approvals.reject', passOn: 'approvals.passOn' } as const;
type Decision = keyof typeof SAVE_LABELS;
const isDecision = (text: string): text is Decision => text in SAVE_LABELS;

/** One approval before the last decision: agree, refuse, or give the step to somebody else. Only the approver can do the first two. */
export function StepDialog({ item, step, readAt, onDone, onReload, onClose }: {
  item: ApprovalItem;
  step: ApprovalStep;
  /** When the list was read. */
  readAt: number;
  onDone: () => void;
  /** Reads the request again and leaves what was typed. */
  onReload: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshApprovals();
  const formId = useId();
  const [approver, setApprover] = useState<Entry | null>(null);
  const mayDecide = step.isMine && step.mayDecide;
  const isLate = step.dueAt !== null && Date.parse(step.dueAt) < readAt;
  // While the approver can decide in time, nobody else may give the step away.
  const mayAct = step.isMine || !step.mayDecide || isLate;
  const form = useForm({
    initial: { decision: mayDecide ? 'approve' : 'passOn', reason: '', internalNote: '', approverId: '' },
    required: ({ decision }) => (decision === 'approve' ? [] : decision === 'reject' ? ['reason'] : ['reason', 'approverId']),
    submit: async ({ decision, reason, internalNote, approverId }) => {
      const params = { path: { orgId, id: item.id, stepId: step.id } };
      const { version } = item;
      const why = reason.trim();
      await (decision === 'approve'
        ? unwrap(api.POST(`${STEP}/approve`, { params, body: { version, reason: why || null } }))
        : decision === 'reject'
          ? unwrap(api.POST(`${STEP}/reject`, { params, body: { version, reason: why, internalNote: internalNote.trim() || null } }))
          : unwrap(api.POST(`${STEP}/pass-on`, { params, body: { version, approverId, reason: why } })));
      await refresh();
      onDone();
    },
  });
  const decision = isDecision(form.values.decision) ? form.values.decision : 'passOn';
  const findApprovers = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/approvers', { params: { path: { orgId, id: item.id }, query } }));
    // The step already waits for this person.
    return items.filter(({ id }) => id !== step.approverId).map(({ id, name }) => ({ id, label: name }));
  }, [orgId, item.id, step.approverId]);
  return (
    <EditDialog
      title={item.title}
      subtitle={item.number}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(SAVE_LABELS[decision])}
      {...(mayAct && { form: formId })}
      onReload={() => {
        form.reset();
        onReload();
      }}
      isKept
      onClose={onClose}
    >
      <RequestFacts item={item} />
      {!step.mayDecide && <Banner status="warning" container="card" title={t('approvals.noRight', { name: step.approverName })} />}
      {step.mayDecide && !step.isMine && <Text>{t(isLate ? 'approvals.notYourStep' : 'approvals.stepWaits', { name: step.approverName })}</Text>}
      {mayAct && (
        <>
          <form id={formId} {...form.formProps}>
            <VStack gap={4}>
              {mayDecide && (
                <RadioList {...form.field('decision')} label={t('approvals.decision')} orientation="horizontal">
                  <RadioListItem value="approve" label={t('approvals.approve')} />
                  <RadioListItem value="reject" label={t('approvals.reject')} />
                  <RadioListItem value="passOn" label={t('approvals.passOn')} />
                </RadioList>
              )}
              <TextArea
                {...form.field('reason')}
                label={t('approvals.reason')}
                description={t(decision === 'reject' ? requesterReads(item) : 'approvals.stepReads')}
              />
              {decision === 'reject' && (
                <TextArea {...form.field('internalNote')} label={t('approvals.note')} description={t('approvals.noteHelp')} />
              )}
            </VStack>
          </form>
          {/* Outside the form, because Enter in a search must not send the decision. */}
          {decision === 'passOn' && (
            <VStack gap={1}>
              <RecordPicker
                label={t('approvals.newApprover')}
                placeholder={t('approvals.findType')}
                none={t('people.none')}
                find={findApprovers}
                value={approver}
                onChange={(next) => {
                  setApprover(next);
                  form.set('approverId', next?.id ?? '');
                }}
                status={form.field('approverId').status}
                isRequired
              />
              <Text type="supporting" color="secondary">{t('approvals.newApproverHelp')}</Text>
            </VStack>
          )}
        </>
      )}
    </EditDialog>
  );
}
