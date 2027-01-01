import { Button } from '@astryxdesign/core/Button';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { allFields } from '../procedures/definition';
import { canReadProcedures, previewAddress } from '../procedures/procedures';
import { TranslatedProcedure } from '../translations/TranslatedProcedure';
import { ProcedureBindDialog } from './ProcedureBindDialog';
import { TemplateApplyDialog } from './TemplateApplyDialog';
import { useBoundProcedure } from './binding';
import { useSendWork } from './fulfilment';
import { useTemplate } from './templates';
import { followUpAddress, type WorkOrderDetails, type WorkOrderStatus } from './workOrders';

const ENDED: readonly WorkOrderStatus[] = ['Closed', 'Cancelled', 'Rejected'];

/** Why the procedure of work cannot change. A request that nobody has approved has not started. */
const closedReason = (status: WorkOrderStatus) => {
  if (status === 'PendingApproval') {
    return 'workProcedure.pending';
  }

  return ENDED.includes(status) ? 'workProcedure.ended' : 'workProcedure.begun';
};

/** The questions of the bound version. They are read when somebody opens them. */
function Questions({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [isOpen, setIsOpen] = useState(false);
  const { data, error } = useBoundProcedure(workOrder, isOpen);
  const { procedure } = workOrder;
  return (
    <Collapsible trigger={t('workProcedure.questions')} isOpen={isOpen} onOpenChange={setIsOpen}>
      {isOpen && (
        <VStack gap={4}>
          <ProblemBanner error={error} />
          {!data && !error && <Spinner label={t('common.loading')} />}
          {data && <TranslatedProcedure key={data.versionId} version={data} />}
          {procedure && canReadProcedures(account) && (
            <Link href={previewAddress(procedure.procedureId, procedure.number)}>{t('workProcedure.tryOut')}</Link>
          )}
        </VStack>
      )}
    </Collapsible>
  );
}

/** The work that the template suggests after some answers. A planner enters it by hand. */
function FollowUps({ workOrder, templateId }: { workOrder: WorkOrderDetails; templateId: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useTemplate(templateId);
  const bound = useBoundProcedure(workOrder, data !== undefined && data.followUps.length > 0);
  const offered = data?.followUps.filter(({ isActive }) => isActive) ?? [];
  if (!error && offered.length === 0) {
    return null;
  }

  const questions = new Map(bound.data ? allFields(bound.data.definition).map(({ id, label }) => [id, label]) : []);
  const canSeeAssets = isAllowedIn(account, 'ViewAssets', workOrder.facilityId);
  return (
    <VStack gap={2}>
      <ProblemBanner error={error ?? bound.error} />
      {offered.length > 0 && (
        <>
          <Text type="label">{t('workProcedure.followUps')}</Text>
          <Text type="supporting" color="secondary">{t('workProcedure.followUpsHelp')}</Text>
          <List hasDividers aria-label={t('workProcedure.followUps')}>
            {offered.map(({ fieldId, templateId: opens, templateName }) => {
              const question = questions.get(fieldId);
              return (
                <ListItem
                  key={fieldId}
                  label={<Link href={followUpAddress(opens, workOrder, canSeeAssets)}>{t('workProcedure.enterFollowUp', { name: templateName })}</Link>}
                  {...(question && { description: <Text type="supporting">{t('workProcedure.afterQuestion', { name: question })}</Text> })}
                />
              );
            })}
          </List>
        </>
      )}
    </VStack>
  );
}

/** The procedure of work with its version. Everybody who sees the work reads it, and a planner binds it until the work starts. */
export function WorkProcedure({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = useOrgId();
  const send = useSendWork();
  const [open, setOpen] = useState<'bind' | 'apply' | null>(null);
  const { id, version, status, facilityId, procedure, template, canBindProcedure } = workOrder;
  // The button that removed the procedure, or the dialog, goes away.
  useFocusAfter(procedure !== null);
  useFocusAfter(open !== null);
  const isPlanner = isAllowedIn(account, 'ManageWorkOrders', facilityId);
  if (!procedure && !template && !isPlanner) {
    return null;
  }

  const remove = () => {
    const body = { version, procedure: null };
    return send([orgId, id, 'procedure', body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/procedure', { params: { path: { orgId, id } }, body, headers }))
    ));
  };
  return (
    <SettingsGroup title={t('workProcedure.title')} help={t('workProcedure.help')}>
      {!procedure && <Text color="secondary">{t('workProcedure.none')}</Text>}
      {(procedure ?? template) && (
        <MetadataList label={HALF_FOR_LABELS}>
          {procedure && <MetadataListItem label={t('procedures.name')}>{procedure.title}</MetadataListItem>}
          {procedure && <MetadataListItem label={t('procedures.version')}>{procedure.number}</MetadataListItem>}
          {template && <MetadataListItem label={t('templates.template')}>{template.name}</MetadataListItem>}
        </MetadataList>
      )}
      {procedure && <Questions key={`${procedure.procedureId} ${procedure.number}`} workOrder={workOrder} />}
      {canBindProcedure && (
        <HStack gap={2} wrap="wrap">
          <Button label={t(procedure ? 'workProcedure.change' : 'workProcedure.bind')} onClick={() => setOpen('bind')} />
          <Button label={t('workProcedure.apply')} onClick={() => setOpen('apply')} />
          {procedure && (
            <ConfirmButton
              label={t('workProcedure.remove')}
              question={t('workProcedure.removeQuestion', { name: procedure.title, number: procedure.number })}
              onConfirm={remove}
              isRepeatable
              subject={`${procedure.procedureId} ${procedure.number}`}
            />
          )}
        </HStack>
      )}
      {isPlanner && !canBindProcedure && (
        <Text type="supporting" color="secondary">{t(closedReason(status))}</Text>
      )}
      {isPlanner && template && <FollowUps workOrder={workOrder} templateId={template.id} />}
      {open === 'bind' && <ProcedureBindDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
      {open === 'apply' && <TemplateApplyDialog workOrder={workOrder} onClose={() => setOpen(null)} />}
    </SettingsGroup>
  );
}
