import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { ReasonFields } from './ReasonFields';
import { TargetFields } from './TargetFields';
import { useSendWork } from './fulfilment';
import { useTarget } from './useTarget';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

const BAD_REQUEST = 400;

interface Props { workOrder: WorkOrderDetails; version: number; onClose: () => void }

/** Opens work for another team out of this one. A technician chooses a team, and a planner can also choose a person. */
export function AddDependentDialog({ workOrder, version: shownVersion, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const account = useSignedIn();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(shownVersion);
  const [type, setType] = useState<Entry | null>(null);
  const isWrongTime = useRef(false);
  const { id, facilityId, timeZone } = workOrder;
  const isPlanner = isAllowedIn(account, 'ManageWorkOrders', facilityId);
  const form = useForm({
    initial: {
      title: '', workTypeId: '', priority: workOrder.priority, dueAt: '', diagnosis: '', reason: '', isRequired: 'true',
      assigneeId: '', teamId: '', departmentId: '',
    },
    required: isPlanner ? ['title', 'workTypeId', 'diagnosis', 'reason'] : ['title', 'workTypeId', 'teamId', 'diagnosis', 'reason'],
    submit: async (values) => {
      const dueAt = values.dueAt ? onlyInstantOf(values.dueAt, timeZone) : null;
      if (isWrongTime.current || (values.dueAt && dueAt === null)) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { dueAt: [isWrongTime.current ? 'invalid' : 'clock_change'] });
      }

      const { assigneeId, teamId, departmentId } = values;
      const body = {
        version, title: values.title.trim(), workTypeId: values.workTypeId, priority: oneOf(PRIORITIES, values.priority) ?? workOrder.priority,
        assignment: assigneeId || teamId || departmentId
          ? { assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null }
          : null,
        dueAt, diagnosis: values.diagnosis.trim(), reason: values.reason.trim(), isRequired: values.isRequired === 'true',
      };
      await send([orgId, id, 'dependents', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/dependents', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  const target = useTarget(form.set);
  // A technician may not read the list of teams, so the server names those that can get this work.
  const findTeams = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(
      api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/dependents/teams', { params: { path: { orgId, id }, query } }),
    );
    return items.map((team) => ({ id: team.id, label: team.name }));
  }, [orgId, id]);
  const { value: due, status: dueStatus } = form.field('dueAt');
  return (
    <EditDialog
      title={t('dependents.add')}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('title')} label={t('requests.subject')} />
          <WorkTypePicker
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
          />
          {isPlanner
            ? <TargetFields target={target} field={form.field} site={facilityId} />
            : (
              <RecordPicker
                label={t('approvals.team')}
                placeholder={t('approvals.findTeam')}
                none={t('teams.none')}
                find={findTeams}
                value={target.team}
                onChange={target.chooseTeam}
                status={form.field('teamId').status}
                isRequired
              />
            )}
          <ReasonFields field={form.field} set={form.set} />
          <Selector
            {...form.field('priority')}
            label={t('requestCategories.priority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
          />
          <DateTimeInput
            label={t('workOrders.due')}
            description={t('workOrders.dueHelp', { zone: timeZone })}
            value={isClockTime(due) ? due : undefined}
            onChange={(next) => form.set('dueAt', next ?? '')}
            onEntryErrorChange={(error) => {
              isWrongTime.current = error !== null;
            }}
            hasClear
            {...(dueStatus && { status: dueStatus })}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
