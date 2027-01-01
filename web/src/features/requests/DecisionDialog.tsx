import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { TargetFields } from '../workOrders/TargetFields';
import { useTarget } from '../workOrders/useTarget';
import { RequestFacts } from './RequestFacts';
import { requesterReads, useRefreshApprovals, type ApprovalItem } from './approvals';

/** The last decision, after every approval step: approve with a target, or reject with a reason. */
export function DecisionDialog({ item, onDone, onReload, onClose }: {
  item: ApprovalItem;
  onDone: () => void;
  /** Reads the request again and leaves what was typed. */
  onReload: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshApprovals();
  const formId = useId();
  // A request of the portal always starts with this built-in type.
  const [type, setType] = useState<Entry | null>({ id: item.workTypeId, label: typeName(t, { key: 'service_request', name: null }) });
  const form = useForm({
    initial: {
      decision: 'approve', priority: item.priority, workTypeId: item.workTypeId, assigneeId: '', teamId: '', departmentId: '',
      message: '', reason: '', internalNote: '',
    },
    required: ({ decision }) => (decision === 'reject' ? ['reason'] : ['workTypeId']),
    submit: async (values) => {
      const params = { path: { orgId, id: item.id } };
      const internalNote = values.internalNote.trim() || null;
      await (values.decision === 'reject'
        ? unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/reject', {
          params, body: { version: item.version, reason: values.reason.trim(), internalNote },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/approve', {
          params,
          body: {
            version: item.version,
            priority: oneOf(PRIORITIES, values.priority) ?? item.priority,
            workTypeId: values.workTypeId,
            assignment: { assigneeId: values.assigneeId || null, teamId: values.teamId || null, departmentId: values.departmentId || null },
            message: values.message.trim() || null,
            internalNote,
          },
        })));
      await refresh();
      onDone();
    },
  });
  const isRejection = form.values.decision === 'reject';
  const target = useTarget(form.set);
  return (
    <EditDialog
      title={item.title}
      subtitle={item.number}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(isRejection ? 'approvals.reject' : 'approvals.approve')}
      isDestructive={isRejection}
      form={formId}
      onReload={() => {
        form.reset();
        onReload();
      }}
      isKept
      onClose={onClose}
    >
      <RequestFacts item={item} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList {...form.field('decision')} label={t('approvals.decision')} orientation="horizontal">
            <RadioListItem value="approve" label={t('approvals.approve')} />
            <RadioListItem value="reject" label={t('approvals.reject')} />
          </RadioList>
          {isRejection
            ? <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t(requesterReads(item))} />
            : (
              <>
                <Selector
                  {...form.field('priority')}
                  label={t('requestCategories.priority')}
                  options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
                />
                <TextArea {...form.field('message')} label={t('approvals.message')} description={t(requesterReads(item))} />
              </>
            )}
          <TextArea {...form.field('internalNote')} label={t('approvals.note')} description={t('approvals.noteHelp')} />
        </VStack>
      </form>
      {/* Outside the form, because Enter in a search must not send the decision. */}
      {!isRejection && (
        <VStack gap={4}>
          <WorkTypePicker
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
          />
          {item.route && <Text type="supporting" color="secondary">{t('approvals.ruleTarget')}</Text>}
          <TargetFields target={target} field={form.field} site={item.facilityId} />
        </VStack>
      )}
    </EditDialog>
  );
}
