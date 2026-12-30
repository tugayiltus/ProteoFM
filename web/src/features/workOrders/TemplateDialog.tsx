import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DepartmentPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { useNumbers } from '../parts/useNumbers';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { procedureEntry, type ProcedureEntry } from '../procedures/procedures';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { FollowUpFields, type FollowUp } from './FollowUpFields';
import { TemplateMaterials } from './TemplateMaterials';
import { checkTemplateParts, choicesOf, numberName, PART_NUMBERS, seenMaterials, templatePartsOf, type TemplatePart } from './templateParts';
import { useRefreshTemplates, type WorkOrderTemplateItem } from './templates';

const BAD_REQUEST = 400;

const followUpsOf = (template: WorkOrderTemplateItem | null): FollowUp[] => (template?.followUps ?? []).map(({ fieldId, templateId, templateName }) => (
  { key: fieldId, fieldId, template: { id: templateId, label: templateName } }
));
const linksOf = (followUps: readonly FollowUp[]) => followUps.map(({ fieldId, template }) => ({ fieldId, templateId: template?.id ?? '' }));

/** What a new or an existing template puts into the form of new work. */
export function TemplateDialog({ template, onClose }: { template: WorkOrderTemplateItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const sees = seenMaterials(useSignedIn());
  const refresh = useRefreshTemplates();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(template);
  const [type, setType] = useState<Entry | null>(start && { id: start.workType.id, label: typeName(t, start.workType) });
  const [department, setDepartment] = useState<Entry | null>(start?.department ? { id: start.department.id, label: start.department.name } : null);
  const [procedure, setProcedure] = useState<ProcedureEntry | null>(start?.procedure ? procedureEntry(start.procedure, start.procedure.publishedNumber) : null);
  // Follow-ups belong to the questions of one procedure. They wait here while another one is tried, so that none is lost.
  const [followUps, setFollowUps] = useState<Readonly<Record<string, FollowUp[]>>>(start?.procedure ? { [start.procedure.id]: followUpsOf(start) } : {});
  const [parts, setParts] = useState(() => templatePartsOf(start));
  const [vendor, setVendor] = useState<Entry | null>(start?.materials.vendor ? { id: start.materials.vendor.id, label: start.materials.vendor.name } : null);
  const numbers = useNumbers();
  // The field keeps a text that is no number to itself, so the form would send the number before it.
  const isEstimateWrong = useRef(false);
  const shown = procedure ? followUps[procedure.id] ?? [] : [];
  const form = useForm({
    initial: {
      name: start?.name ?? '',
      title: start?.title ?? '',
      description: start?.description ?? '',
      workTypeId: start?.workType.id ?? '',
      priority: start?.priority ?? 'None',
      estimateMinutes: start?.estimateMinutes?.toString() ?? '',
      departmentId: start?.department?.id ?? '',
      procedureId: start?.procedure?.id ?? '',
      followUps: JSON.stringify(linksOf(followUpsOf(start))),
      parts: JSON.stringify(choicesOf(templatePartsOf(start))),
      // The server names these fields for any line of the parts. The values stand in the lines.
      quantity: '',
      spareQuantity: '',
      needsSerial: '',
      expectedCost: start?.materials.expectedCost?.toString() ?? '',
      currency: start?.materials.currency ?? '',
      documentId: start?.materials.document?.id ?? '',
      vendorId: start?.materials.vendor?.id ?? '',
      requiresParts: start?.materials.requiresParts ? 'yes' : '',
    },
    required: ['name', 'title', 'description', 'workTypeId'],
    submit: async (values) => {
      if (isEstimateWrong.current) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { estimateMinutes: ['invalid'] });
      }

      const links = linksOf(shown);
      if (links.some(({ fieldId, templateId }) => !fieldId || !templateId)) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { followUps: ['required'] });
      }

      if (sees.parts) {
        numbers.check(parts.flatMap(({ key }) => PART_NUMBERS.map((name) => numberName(key, name))));
        checkTemplateParts(parts);
      }

      if (sees.cost) {
        numbers.check(['expectedCost']);
      }

      const body = {
        name: values.name.trim(),
        title: values.title.trim(),
        description: values.description.trim(),
        workTypeId: values.workTypeId,
        priority: oneOf(PRIORITIES, values.priority) ?? 'None',
        estimateMinutes: values.estimateMinutes === '' ? null : Number(values.estimateMinutes),
        departmentId: values.departmentId || null,
        procedureId: values.procedureId || null,
        followUps: links,
        // What is hidden from the person is left out, so the server keeps it.
        materials: {
          ...(sees.parts && { parts: choicesOf(parts) }),
          ...(sees.cost && {
            expectedCost: values.expectedCost === '' ? null : Number(values.expectedCost),
            currency: values.currency.trim() || null,
          }),
          ...(sees.vendor && { vendorId: values.vendorId || null }),
          documentId: values.documentId || null,
          requiresParts: values.requiresParts !== '',
        },
      };
      await numbers.explain(PART_NUMBERS, () => (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/work-order-templates/{id}', {
          params: { path: { orgId, id: start.id } },
          body: { version: start.version, ...body },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/work-order-templates', { params: { path: { orgId } }, body }))));
      await refresh();
      onClose();
    },
  });
  const show = (next: FollowUp[]) => form.set('followUps', JSON.stringify(linksOf(next)));
  const chooseProcedure = (next: ProcedureEntry | null) => {
    setProcedure(next);
    form.set('procedureId', next?.id ?? '');
    show(next ? followUps[next.id] ?? [] : []);
    // A document belongs to its procedure.
    form.set('documentId', next && next.id === start?.procedure?.id ? start.materials.document?.id ?? '' : '');
  };
  const changeParts = (next: TemplatePart[]) => {
    setParts(next);
    form.set('parts', JSON.stringify(choicesOf(next)));
    for (const name of [...PART_NUMBERS, 'needsSerial'] as const) {
      form.set(name, '');
    }
  };
  const isArchived = start?.procedure?.isActive === false && start.procedure.id === procedure?.id;
  const { value: estimate, ...estimateField } = form.field('estimateMinutes');
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('templates.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <TextInput {...form.field('title')} label={t('requests.subject')} />
          <TextArea {...form.field('description')} label={t('requests.description')} />
          <WorkTypePicker
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
          />
          <Selector
            {...form.field('priority')}
            label={t('requestCategories.priority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
          />
          <NumberInput
            {...estimateField}
            label={t('workOrders.estimate')}
            units={t('workOrders.minutes')}
            value={estimate === '' ? null : Number(estimate)}
            onChange={(value) => form.set('estimateMinutes', value?.toString() ?? '')}
            onEntryErrorChange={(error) => {
              isEstimateWrong.current = error !== null;
            }}
            isIntegerOnly
            hasClear
          />
          <DepartmentPicker
            value={department}
            onChange={(next) => {
              setDepartment(next);
              form.set('departmentId', next?.id ?? '');
            }}
            status={form.field('departmentId').status}
          />
          <ProcedurePicker value={procedure} onChange={chooseProcedure} status={form.field('procedureId').status} />
          {isArchived && <Text color="secondary">{t('templates.archivedProcedure')}</Text>}
          {procedure
            ? (
              <FollowUpFields
                key={procedure.id}
                procedure={procedure}
                ownId={start?.id}
                followUps={shown}
                onChange={(next) => {
                  setFollowUps((current) => ({ ...current, [procedure.id]: next }));
                  show(next);
                }}
                status={form.field('followUps').status}
              />
            )
            : <Text type="supporting" color="secondary">{t('templates.noQuestions')}</Text>}
          <TemplateMaterials
            form={form}
            numbers={numbers}
            parts={parts}
            onParts={changeParts}
            vendor={vendor}
            onVendor={(next) => {
              setVendor(next);
              form.set('vendorId', next?.id ?? '');
            }}
            procedure={procedure}
            document={start?.materials.document ?? null}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
