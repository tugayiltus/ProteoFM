import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { useAllVersions, type ProcedureEntry } from '../procedures/procedures';
import { useSendWork } from './fulfilment';
import { useWorkOrder, type WorkOrderDetails } from './workOrders';

/** Chooses the procedure of work and its version. The newest one is proposed. */
export function ProcedureBindDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const send = useSendWork();
  // What the person saw stays the base, also when the page behind has been read again.
  const [base, setBase] = useState(workOrder);
  const { id, title, version, procedure: bound } = base;
  const { refetch } = useWorkOrder(id);
  const [chosen, setChosen] = useState<ProcedureEntry | null>(null);
  const versions = useAllVersions(chosen?.id ?? null);
  const form = useForm({
    initial: { procedureId: '', number: '' },
    required: ({ procedureId }) => (procedureId ? ['procedureId', 'number'] : ['procedureId']),
    serverNames: { procedureId: 'procedure' },
    submit: async ({ procedureId, number }) => {
      const body = { version, procedure: { procedureId, number: Number(number) } };
      await send([orgId, id, 'procedure', body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/procedure', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  /** Reads the work again and keeps the choice, unless the work has begun since. After a failed reading the refusal stays. */
  const reload = async () => {
    const { data, isError } = await refetch();
    if (isError) {
      return;
    }

    if (data?.canBindProcedure === false) {
      onClose();
    } else if (data) {
      setBase(data);
      form.reset();
    }
  };
  const numbers = versions.data?.map(({ number }) => number) ?? (chosen ? [chosen.number] : []);
  const newest = Math.max(...numbers);
  return (
    <EditDialog
      title={t(bound ? 'workProcedure.change' : 'workProcedure.bind')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void reload()}
      isKept
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {bound && <Text>{t('workProcedure.present', { name: bound.title, number: bound.number })}</Text>}
          <ProcedurePicker
            value={chosen}
            onChange={(next) => {
              setChosen(next);
              form.set('procedureId', next?.id ?? '');
              form.set('number', next ? String(next.number) : '');
            }}
            status={form.field('procedureId').status}
            isRequired
          />
          <ProblemBanner error={versions.error} />
          {chosen && (
            <Selector
              {...form.field('number')}
              label={t('procedures.version')}
              description={t('workProcedure.versionHelp')}
              options={numbers.map((number) => ({
                value: String(number), label: t(number === newest ? 'workProcedure.newest' : 'procedures.versionNumber', { number }),
              }))}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
