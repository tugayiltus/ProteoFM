import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PersonField } from '../assets/PersonField';
import { DepartmentPicker, LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, placeName, type Entry } from '../assets/assets';
import type { PersonItem } from '../members/PeoplePicker';
import { PRIORITIES, typeName, useTypeSearch } from '../workCatalog/workCatalog';
import { Photos } from './Photos';
import { useRefreshApprovals, type ApprovalItem } from './approvals';

/** Everything that a decision needs, and the decision itself: approve with a target, or reject with a reason. */
export function DecisionDialog({ item, onClose }: { item: ApprovalItem; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const refresh = useRefreshApprovals();
  const formId = useId();
  const searchTypes = useTypeSearch();
  // A request of the portal always starts with this built-in type.
  const [type, setType] = useState<Entry | null>({ id: item.workTypeId, label: typeName(t, { key: 'service_request', name: null }) });
  const [person, setPerson] = useState<PersonItem | null>(null);
  const [team, setTeam] = useState<Entry | null>(null);
  const [department, setDepartment] = useState<Entry | null>(null);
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
  const findTypes = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...searchTypes(search), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-types', { params: { path: { orgId }, query } }));
    return items.map((one) => ({ id: one.id, label: typeName(t, one) }));
  }, [orgId, searchTypes, t]);
  const findTeams = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: item.facilityId, active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, item.facilityId]);
  // Work waits with a team or with a department, never with both.
  const chooseTeam = (next: Entry | null) => {
    setTeam(next);
    form.set('teamId', next?.id ?? '');
    if (next) {
      setDepartment(null);
      form.set('departmentId', '');
    }
  };
  const chooseDepartment = (next: Entry | null) => {
    setDepartment(next);
    form.set('departmentId', next?.id ?? '');
    if (next) {
      setTeam(null);
      form.set('teamId', '');
    }
  };
  const canSeeMembers = isAllowedIn(account, 'ViewMembers', item.facilityId);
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
        {item.asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(item.asset).label}</MetadataListItem>}
        <MetadataListItem label={t('requests.category')}>{item.categoryName}</MetadataListItem>
        <MetadataListItem label={t('approvals.requester')}>{item.requesterName}</MetadataListItem>
      </MetadataList>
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
          <RecordPicker
            label={t('approvals.workType')}
            placeholder={t('approvals.findType')}
            none={t('workTypes.none')}
            find={findTypes}
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
            isRequired
          />
          {canSeeMembers && (
            <PersonField
              label={t('approvals.person')}
              person={person}
              onChange={(next) => {
                setPerson(next);
                form.set('assigneeId', next?.id ?? '');
              }}
              site={item.facilityId}
              canChoose
              status={form.field('assigneeId').status}
            />
          )}
          <RecordPicker
            label={t('approvals.team')}
            placeholder={t('approvals.findTeam')}
            none={t('teams.none')}
            find={findTeams}
            value={team}
            onChange={chooseTeam}
            status={form.field('teamId').status}
          />
          <DepartmentPicker value={department} onChange={chooseDepartment} status={form.field('departmentId').status} />
        </VStack>
      )}
    </EditDialog>
  );
}
