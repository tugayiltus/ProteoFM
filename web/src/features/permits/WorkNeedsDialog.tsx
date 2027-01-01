import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { permitTypeName, useAllPermitTypes, useSendPermit } from './permits';

interface Props { workOrder: WorkOrderDetails; permits: components['schemas']['WorkOrderPermits']; onSaved: () => void; onClose: () => void }

const listOf = (text: string) => text.split(' ').filter(Boolean);

/**
 * Chooses the permits that this one work needs, besides those of its kind and its category.
 * Taking a need away asks for a reason and for somebody who has no part in the work.
 */
export function WorkNeedsDialog({ workOrder: { id: workOrderId, title }, permits, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const types = useAllPermitTypes();
  const { orgId, send, refresh } = useSendPermit();
  // What falls away is measured against what the person has read.
  const [{ needs, canLift }] = useState(permits);
  const own = needs.filter(({ isOwn }) => isOwn).map(({ type }) => type.id);
  const others = needs.filter(({ isOwn }) => !isOwn);
  const lifts = (chosen: string) => own.some((id) => !listOf(chosen).includes(id));
  const form = useForm({
    initial: { permitTypeIds: own.join(' '), reason: '' },
    required: ({ permitTypeIds }) => (lifts(permitTypeIds) ? ['reason'] : []),
    submit: async ({ permitTypeIds, reason }) => {
      const body = { permitTypeIds: listOf(permitTypeIds), reason: lifts(permitTypeIds) ? reason.trim() : null };
      await send(['needs', workOrderId, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{workOrderId}/permit-requirements', { params: { path: { orgId, workOrderId } }, headers, body }))
      ));
      onSaved();
    },
  });
  const chosen = form.field('permitTypeIds');
  const offered = (types.data ?? []).filter(({ id, isActive, publishedNumber }) => own.includes(id) || (isActive && publishedNumber !== null));
  return (
    <EditDialog
      title={t('permits.changeNeeds')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={types.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {others.length > 0 && (
            <Text>{t('permits.neededAnyway', { types: others.map(({ type }) => permitTypeName(t, type)).join(', ') })}</Text>
          )}
          <CheckboxList
            label={t('permits.needs')}
            description={t('permits.needsHelp')}
            value={listOf(chosen.value)}
            onChange={(ids) => chosen.onChange(ids.join(' '))}
            {...(chosen.status && { status: chosen.status })}
          >
            {offered.map((one) => (
              <CheckboxListItem
                key={one.id}
                value={one.id}
                label={permitTypeName(t, one)}
                isDisabled={!canLift && own.includes(one.id)}
                {...(!canLift && own.includes(one.id) && { description: <Text type="supporting">{t('permits.othersLift')}</Text> })}
              />
            ))}
          </CheckboxList>
          {lifts(chosen.value) && <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('permits.liftHelp')} />}
        </VStack>
      </form>
    </EditDialog>
  );
}
