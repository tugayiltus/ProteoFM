import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { assetEntry, oneOf, placeName, useOrgId, type Entry } from '../assets/assets';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { TargetFields } from '../workOrders/TargetFields';
import { useTarget } from '../workOrders/useTarget';
import { useWorkOrder } from '../workOrders/workOrders';
import { Photos } from './Photos';
import { useRefreshApprovals, type ApprovalItem } from './approvals';

/** The form of the request. The list only says that there is one. */
function SentForm({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useWorkOrder(id);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.form && <FormAnswers fields={data.form.fields} />}
    </>
  );
}

/** Everything that a decision needs, and the decision itself: approve with a target, or reject with a reason. */
export function DecisionDialog({ item, onClose }: { item: ApprovalItem; onClose: () => void }) {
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
      onClose();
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
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Text>{item.description}</Text>
      <MetadataList>
        <MetadataListItem label={t('requests.place')}>{placeName(item.place)}</MetadataListItem>
        {item.asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, item.asset).label}</MetadataListItem>}
        <MetadataListItem label={t('requests.category')}>{item.categoryName}</MetadataListItem>
        <MetadataListItem label={t('approvals.requester')}>{item.requesterName}</MetadataListItem>
      </MetadataList>
      {item.hasForm && <SentForm id={item.id} />}
      {item.files.length > 0 && <Photos files={item.files} />}
      {item.similar.length > 0 && (
        <List header={<Text weight="semibold">{t('approvals.similar')}</Text>} aria-label={t('approvals.similar')} density="compact">
          {item.similar.map(({ id, number, title, status }) => (
            <ListItem key={id} label={title} description={`${number} · ${t(`workStatus.${status}`)}`} />
          ))}
        </List>
      )}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList {...form.field('decision')} label={t('approvals.decision')} orientation="horizontal">
            <RadioListItem value="approve" label={t('approvals.approve')} />
            <RadioListItem value="reject" label={t('approvals.reject')} />
          </RadioList>
          {isRejection
            ? <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('approvals.requesterReads')} />
            : (
              <>
                <Selector
                  {...form.field('priority')}
                  label={t('requestCategories.priority')}
                  options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
                />
                <TextArea {...form.field('message')} label={t('approvals.message')} description={t('approvals.requesterReads')} />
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
          <TargetFields target={target} field={form.field} site={item.facilityId} />
        </VStack>
      )}
    </EditDialog>
  );
}
