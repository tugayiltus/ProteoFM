import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useOrgId } from '../assets/assets';
import { TemplatePicker, type TemplateEntry } from './TemplatePicker';
import { useTemplateDifference, type TemplateDifference, type TemplateValues } from './binding';
import { useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

type ValueName = keyof TemplateValues;

const NAMES = ['description', 'estimateMinutes', 'team', 'department', 'procedure'] as const satisfies readonly ValueName[];
const LABELS = {
  description: 'requests.description', estimateMinutes: 'workOrders.estimate', team: 'approvals.team', department: 'departments.department',
  procedure: 'workProcedure.title',
} as const satisfies Record<ValueName, string>;
/** The refusals after which the comparison on the screen is out of date. */
const OVERTAKEN = ['version.conflict', 'work_order.template_overwrites'];

/** One value in words, or null when it is empty. */
function valueText(t: TFunction, name: ValueName, values: TemplateValues): string | null {
  switch (name) {
    case 'description':
      return values.description || null;
    case 'estimateMinutes':
      return values.estimateMinutes === null ? null : `${values.estimateMinutes} ${t('workOrders.minutes')}`;
    case 'procedure':
      return values.procedure && t('workProcedure.named', { name: values.procedure.title, number: values.procedure.number });
    default:
      return values[name]?.name ?? null;
  }
}

/** The values that the template changes, and the procedure also when it stays. */
function Comparison({ difference, seen }: { difference: TemplateDifference; seen: TemplateDifference | null }) {
  const { t } = useTranslation();
  const rows = NAMES.map((name) => {
    const before = valueText(t, name, difference.current);
    const after = valueText(t, name, difference.proposed);
    const isNew = seen !== null && (valueText(t, name, seen.current) !== before || valueText(t, name, seen.proposed) !== after);
    return { name, before, after, isNew, isReplaced: difference.overwrites.includes(name) };
  });
  const isAnyChanged = rows.some(({ before, after }) => before !== after);
  return (
    <VStack gap={4} role="group" aria-label={t('workProcedure.comparison')}>
      <Heading level={4} accessibilityLevel={3}>{t('workProcedure.comparison')}</Heading>
      {!isAnyChanged && <Text>{t('workProcedure.nothing')}</Text>}
      {difference.overwrites.length > 0 && <Text>{t('workProcedure.losses')}</Text>}
      {rows.filter(({ name, before, after, isNew }) => before !== after || isNew || (name === 'procedure' && after)).map((row) => (
        <VStack key={row.name} gap={1} role="group" aria-label={t(LABELS[row.name])}>
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Text type="label">{t(LABELS[row.name])}</Text>
            {row.before === row.after
              ? <Badge variant="neutral" label={t('workProcedure.stays')} />
              : <Badge variant={row.isReplaced ? 'warning' : 'info'} label={t(row.isReplaced ? 'workProcedure.replaced' : 'workProcedure.filled')} />}
            {row.isNew && <Badge variant="error" label={t('workProcedure.isNew')} />}
          </HStack>
          <MetadataList>
            <MetadataListItem label={t('workProcedure.before')}>{row.before ?? t('workProcedure.empty')}</MetadataListItem>
            <MetadataListItem label={t('workProcedure.after')}>{row.after ?? t('workProcedure.empty')}</MetadataListItem>
          </MetadataList>
        </VStack>
      ))}
    </VStack>
  );
}

/** Fills existing work from a template. The person sees what changes first, and only then says yes. */
export function TemplateApplyDialog({ workOrder: { id, title }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWork();
  const refresh = useRefreshWorkOrders();
  const [template, setTemplate] = useState<TemplateEntry | null>(null);
  // The comparison to which the person has said yes. Only a refused yes leaves it here.
  const [seen, setSeen] = useState<TemplateDifference | null>(null);
  const comparison = useTemplateDifference(id, template?.id ?? null);
  const apply = useMutation({
    mutationFn: ({ templateId, templateVersion, version, overwrites, proposed }: TemplateDifference) => {
      const body = { version, templateId, templateVersion, procedureNumber: proposed.procedure?.number ?? null, isConfirmed: overwrites.length > 0 };
      // After a refusal the work is read again, and the comparison with it.
      return send([orgId, id, 'template', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/template', { params: { path: { orgId, id } }, body, headers }))
      ));
    },
    onSuccess: onClose,
  });
  const isOvertaken = apply.error instanceof ApiError && OVERTAKEN.includes(apply.error.code);
  const difference = comparison.error ? undefined : comparison.data;
  return (
    <EditDialog
      title={t('workProcedure.apply')}
      subtitle={title}
      error={comparison.error ?? (isOvertaken ? null : apply.error)}
      isUnsaved={template !== null && !apply.isPending && !apply.isSuccess}
      isSaving={apply.isPending || (difference !== undefined && comparison.isFetching)}
      saveLabel={t(difference && difference.overwrites.length > 0 ? 'workProcedure.replaceNow' : 'workProcedure.applyNow')}
      {...(difference && {
        onSave: () => {
          setSeen(difference);
          apply.mutate(difference);
        },
      })}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={apply.error} />
      <Text color="secondary">{t('workProcedure.applyHelp')}</Text>
      <TemplatePicker
        value={template}
        onChange={(next) => {
          setTemplate(next);
          setSeen(null);
          apply.reset();
        }}
        status={undefined}
        isRequired
      />
      {isOvertaken && !comparison.isFetching && difference && (
        <Banner role="alert" status="warning" container="card" title={t('workProcedure.overtaken')} />
      )}
      {template && comparison.isPending && <Spinner label={t('common.loading')} />}
      {difference && <Comparison difference={difference} seen={isOvertaken ? seen : null} />}
    </EditDialog>
  );
}
