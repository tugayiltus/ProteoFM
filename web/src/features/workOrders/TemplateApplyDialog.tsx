import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useFocusAfter } from '../../shell/useFocusAfter';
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
      return values.estimateMinutes === null ? null : t('maintenance.duration', { count: values.estimateMinutes });
    case 'procedure':
      return values.procedure && t('workProcedure.named', { name: values.procedure.title, number: values.procedure.number });
    default:
      return values[name]?.name ?? null;
  }
}

const isSame = (t: TFunction, one: TemplateValues, other: TemplateValues) => NAMES.every((name) => valueText(t, name, one) === valueText(t, name, other));

function Value({ text }: { text: string | null }) {
  const { t } = useTranslation();
  return <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{text ?? t('workProcedure.empty')}</Text>;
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
    <VStack gap={4}>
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
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('workProcedure.before')}><Value text={row.before} /></MetadataListItem>
            <MetadataListItem label={t('workProcedure.after')}><Value text={row.after} /></MetadataListItem>
          </MetadataList>
        </VStack>
      ))}
    </VStack>
  );
}

/** Fills existing work from a template. The person sees what changes first, and only then says yes. */
export function TemplateApplyDialog({ workOrder: { id, title, template: linked }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWork();
  const refresh = useRefreshWorkOrders();
  const [template, setTemplate] = useState<TemplateEntry | null>(null);
  // The comparison to which the person has said yes. Only a yes that failed leaves it here.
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
  const difference = comparison.error ? undefined : comparison.data;
  // Until the comparison has been read again, nothing can be said about what became of the yes.
  const read = apply.error && seen && !comparison.isFetching ? difference : undefined;
  const isLost = isPassing(apply.error);
  const hasMoved = read && seen && JSON.stringify(read) !== JSON.stringify(seen);
  // The answer got lost, but the work has what the template proposed: the template must not be applied a second time.
  const hasArrived = isLost && read && seen && read.version !== seen.version && isSame(t, read.current, seen.proposed)
    && (linked?.id === seen.templateId || !isSame(t, seen.current, seen.proposed));
  const isRefused = apply.error instanceof ApiError && OVERTAKEN.includes(apply.error.code);
  const isOvertaken = !hasArrived && read !== undefined && (hasMoved || isRefused);
  const outcome = useRef<HTMLElement>(null);
  // The button that read the comparison again, or the one that said yes, can be gone.
  useFocusAfter(comparison.isFetching || apply.isPending, outcome);
  const canApply = difference && !hasArrived;
  return (
    <EditDialog
      title={t('workProcedure.apply')}
      subtitle={title}
      error={comparison.error || isRefused || isLost ? null : apply.error}
      isUnsaved={template !== null && !hasArrived && !apply.isPending && !apply.isSuccess}
      isSaving={apply.isPending || (difference !== undefined && comparison.isFetching)}
      saveLabel={hasArrived ? t('common.close') : t(difference && difference.overwrites.length > 0 ? 'workProcedure.replaceNow' : 'workProcedure.applyNow')}
      {...(hasArrived && { onSave: onClose })}
      {...(canApply && {
        onSave: () => {
          setSeen(difference);
          apply.mutate(difference);
        },
      })}
      onReload={() => void refresh()}
      onClose={onClose}
    >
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
      <VStack ref={outcome} gap={4} role="group" aria-label={t('workProcedure.comparison')} tabIndex={-1}>
        <ProblemBanner
          error={comparison.error}
          endContent={<Button label={t('workProcedure.readAgain')} onClick={() => void refresh()} />}
        />
        {!hasArrived && !isOvertaken && <Unconfirmed error={apply.error} />}
        {hasArrived && <Banner role="status" status="success" container="card" title={t('workProcedure.arrived')} />}
        {isOvertaken && (
          <Banner role="alert" status="warning" container="card" title={t(isLost ? 'workProcedure.uncertain' : 'workProcedure.overtaken')} />
        )}
        {template && comparison.isPending && <Spinner label={t('common.loading')} />}
        {canApply && <Comparison difference={difference} seen={isOvertaken ? seen : null} />}
      </VStack>
    </EditDialog>
  );
}
