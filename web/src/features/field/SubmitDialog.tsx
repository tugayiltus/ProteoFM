import { Banner } from '@astryxdesign/core/Banner';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useKept } from '../../shell/useKept';
import { useOrgId } from '../assets/assets';
import { useFieldConditions, type FieldConditionItem } from '../fieldRules/conditions';
import { useDetailOf } from '../fieldRules/fieldRules';
import { useActiveClosureCodes } from '../workCatalog/workCatalog';
import { useSendWork } from '../workOrders/fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';

const NO_CONDITIONS: readonly FieldConditionItem[] = [];
const EMPTY = { solution: '', closureCodeId: '' };

/** Delivers finished work to the reviewer, with a summary and what the category asks for. */
export function SubmitDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const { id, title, evidence } = workOrder;
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(workOrder.version);
  const detailOf = useDetailOf();
  const { data: codes, error: codesError } = useActiveClosureCodes();
  // The dialog is closed to add a photo or time that the server asks for. What was written has to be there afterwards.
  const [draft, keepDraft] = useKept<typeof EMPTY>(orgId, 'submit', id);
  const form = useForm({
    initial: draft ?? EMPTY,
    required: evidence.requiresClosureCode ? ['solution', 'closureCodeId'] : ['solution'],
    submit: async ({ solution, closureCodeId }) => {
      const body = { version, solution: solution.trim(), closureCodeId: closureCodeId || null };
      await send([orgId, id, 'submit', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/submit', { params: { path: { orgId, id } }, body, headers }))
      ));
      keepDraft(null);
      onClose();
    },
  });
  const code = form.field('closureCodeId');
  const { data: conditions = NO_CONDITIONS } = useFieldConditions(id);
  // A step has its own check in the inspection. The hand-in never asks for it.
  const missing = conditions.filter(({ stage, isMet }) => stage === 'HandIn' && !isMet);
  const note = missing.find(({ kind }) => kind === 'SolutionNote');
  const others = missing.filter(({ kind }) => kind !== 'SolutionNote').map(({ kind }) => t(`fieldRules.kind.${kind}`));
  return (
    <EditDialog
      title={t('fieldWork.submit')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('fieldWork.submit')}
      form={formId}
      onReload={() => void refresh()}
      onClose={() => {
        keepDraft(form.values);
        onClose();
      }}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={codesError} />
      {evidence.requiresPhoto && <Banner status="info" container="card" title={t('fieldWork.photoNeeded')} />}
      {others.length > 0 && <Banner status="warning" container="card" title={t('fieldRules.stillOpen', { conditions: [...new Set(others)].join(', ') })} />}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextArea
            {...form.field('solution')}
            label={t('fieldWork.solution')}
            description={[t('fieldWork.solutionHelp'), note && detailOf(note)].filter(Boolean).join(' ')}
          />
          <Selector
            {...code}
            label={t('closureCodes.code')}
            placeholder={t('common.choose')}
            value={code.value || null}
            onChange={(value) => form.set('closureCodeId', value ?? '')}
            options={(codes ?? []).map(({ id: value, name }) => ({ value, label: name }))}
            hasClear
            hasSearch
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
