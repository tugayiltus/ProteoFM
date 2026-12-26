import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useId, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime, isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { SEVERITIES, useRefreshFindings, useSendFinding, type FindingDetails } from './findings';

const BAD_REQUEST = 400;

/** Says who corrects the finding, until when and how serious it is. */
export function AssignFindingDialog({ finding: { id, item, version: shownVersion }, onClose }: { finding: FindingDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshFindings();
  const send = useSendFinding();
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(shownVersion);
  const [person, setPerson] = useState<Entry | null>(
    item.responsibleId ? { id: item.responsibleId, label: item.responsibleName ?? '–' } : null,
  );
  const isWrongTime = useRef(false);
  const { facilityId, timeZone, isCriticalQuestion } = item;
  const [startOfDue] = useState(() => (item.dueAt ? clockTime(item.dueAt, timeZone) : ''));
  const form = useForm({
    initial: { severity: item.severity, responsibleId: item.responsibleId ?? '', dueAt: startOfDue },
    required: ['severity', 'responsibleId', 'dueAt'],
    submit: async (values) => {
      // An unchanged time goes back as it came, because the field knows no seconds.
      const dueAt = values.dueAt === startOfDue && item.dueAt ? item.dueAt : onlyInstantOf(values.dueAt, timeZone);
      if (isWrongTime.current || dueAt === null) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { dueAt: [isWrongTime.current ? 'invalid' : 'clock_change'] });
      }

      const body = { version, severity: oneOf(SEVERITIES, values.severity) ?? item.severity, responsibleId: values.responsibleId, dueAt };
      await send([orgId, id, 'assign', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/findings/{id}/assign', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  const findPeople = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/assignees', { params: { path: { orgId }, query } }));
    return items.map(({ id: personId, name }) => ({ id: personId, label: name }));
  }, [orgId, facilityId]);
  const { value: due, status: dueStatus } = form.field('dueAt');
  return (
    <EditDialog
      title={t('findings.assign')}
      subtitle={item.title}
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
          <RecordPicker
            label={t('workOrders.responsible')}
            placeholder={t('workOrders.findTechnician')}
            none={t('people.none')}
            find={findPeople}
            value={person}
            onChange={(next) => {
              setPerson(next);
              form.set('responsibleId', next?.id ?? '');
            }}
            status={form.field('responsibleId').status}
            isRequired
          />
          <DateTimeInput
            label={t('workOrders.due')}
            description={t('workOrders.dueHelp', { zone: timeZone })}
            value={isClockTime(due) ? due : undefined}
            onChange={(next) => form.set('dueAt', next ?? '')}
            onEntryErrorChange={(error) => {
              isWrongTime.current = error !== null;
            }}
            isRequired
            hasClear
            {...(dueStatus && { status: dueStatus })}
          />
          <Selector
            {...form.field('severity')}
            label={t('findings.severity')}
            {...(isCriticalQuestion && { description: t('findings.criticalQuestion') })}
            options={SEVERITIES.filter((value) => !isCriticalQuestion || value === 'Critical').map((value) => ({ value, label: t(`assets.${value}`) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
