import { Banner } from '@astryxdesign/core/Banner';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useActiveClosureCodes } from '../workCatalog/workCatalog';
import { useWorkFiles } from '../workOrders/fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';

/** Delivers finished work to the reviewer, with a summary and what the category asks for. */
export function SubmitDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const { id, title, evidence } = workOrder;
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(workOrder.version);
  const { data: codes, error: codesError } = useActiveClosureCodes();
  const { data: files } = useWorkFiles(id);
  // The server decides whether a photo counts. Without any photo the answer is known before the summary is written.
  const isPhotoMissing = evidence.requiresPhoto && files?.every(({ contentType }) => !contentType.startsWith('image/')) === true;
  const form = useForm({
    initial: { solution: '', closureCodeId: '' },
    required: evidence.requiresClosureCode ? ['solution', 'closureCodeId'] : ['solution'],
    submit: async ({ solution, closureCodeId }) => {
      const body = { version, solution: solution.trim(), closureCodeId: closureCodeId || null };
      await sendOnce([orgId, id, 'submit', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/submit', { params: { path: { orgId, id } }, body, headers }))
      ));
      await refresh();
      onClose();
    },
  });
  const code = form.field('closureCodeId');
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
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={codesError} />
      {isPhotoMissing && <Banner status="warning" container="card" title={t('problem.work_order_photo_required')} />}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextArea {...form.field('solution')} label={t('fieldWork.solution')} description={t('fieldWork.solutionHelp')} />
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
