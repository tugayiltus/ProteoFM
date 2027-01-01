import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { clockTime, onlyInstantOf } from '../../shell/zonedTime';
import { AssetPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, type Entry } from '../assets/assets';
import { CreationConditions } from '../fieldRules/CreationConditions';
import { useCreationConditions } from '../fieldRules/creation';
import { placesIn, type LocationItem } from '../locations/locations';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import type { ProcedureEntry } from '../procedures/procedures';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { TargetFields } from './TargetFields';
import { TemplateField } from './TemplateField';
import type { WorkOrderTemplateItem } from './templates';
import { useTarget } from './useTarget';
import type { WorkOrderDetails } from './workOrders';

type NewWorkOrder = components['schemas']['NewWorkOrder'];
/** The fields that show a time as the clocks of the site do. */
type TimeField = 'dueAt' | 'remindAt';

const BAD_REQUEST = 400;

export interface WorkOrderFormProps {
  tree: LocationItem[];
  /** The work order that is being changed. It keeps its site, and whoever has the work keeps it. */
  edited?: WorkOrderDetails;
  /** The asset that new work starts with. */
  asset?: { id: string; code: string; name: string; facilityId: string; isSample: boolean } | null;
  /** The place that new work without an asset starts with. */
  place?: Pick<LocationItem, 'id' | 'kind' | 'facilityId'> | null;
  /** The template that new work starts with. */
  template?: WorkOrderTemplateItem | null;
  onSave: (input: NewWorkOrder) => Promise<unknown>;
  onReload?: () => Promise<unknown>;
  /** The work cannot be changed any more. What was typed stays to be read and copied. */
  isLocked?: boolean;
  /** Further fields before those of the work. `onSave` checks and sends them. */
  extra?: ReactNode;
  /** Whether something in the further fields would be lost by leaving. */
  isExtraUnsaved?: boolean;
  /** What the button says when it does more than create the work. */
  saveLabel?: string;
}

/** The values that a template brings. An inactive type takes no new work, so the person chooses another one. */
const valuesOf = (template: WorkOrderTemplateItem) => ({
  title: template.title,
  description: template.description,
  workTypeId: template.workType.isActive ? template.workType.id : '',
  priority: template.priority,
  estimateMinutes: template.estimateMinutes?.toString() ?? '',
});
const departmentOf = (template: WorkOrderTemplateItem | null): Entry | null => (
  template?.department ? { id: template.department.id, label: template.department.name } : null
);

/** A new or an existing work order. */
export function WorkOrderForm({
  tree, edited, asset: firstAsset = null, place = null, template: firstTemplate = null, onSave, onReload, isLocked = false,
  extra, isExtraUnsaved = false, saveLabel,
}: WorkOrderFormProps) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const startAsset = edited ? edited.asset : firstAsset;
  const [asset, setAsset] = useState<Entry | null>(startAsset && assetEntry(t, startAsset));
  const [category, setCategory] = useState<Entry | null>(edited?.category ? { id: edited.category.id, label: edited.category.name } : null);
  const typeOf = (source: WorkOrderTemplateItem | null) => (
    source?.workType.isActive ? { id: source.workType.id, label: typeName(t, source.workType) } : null
  );
  const [type, setType] = useState<Entry | null>(edited ? { id: edited.workType.id, label: typeName(t, edited.workType) } : typeOf(firstTemplate));
  const [template, setTemplate] = useState(firstTemplate);
  const [procedure, setProcedure] = useState<ProcedureEntry | null>(null);
  // These fields keep a text that is no value to themselves, so the form would send the value before it.
  const wrongEntries = useRef({ dueAt: false, remindAt: false, estimateMinutes: false });
  // The person who asked chose a category, so one stays.
  const needsCategory = edited?.isRequest === true;
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? edited?.timeZone ?? account.organization.timeZone;
  const startOf = (name: TimeField) => {
    const instant = edited?.[name];
    return edited && instant ? clockTime(instant, edited.timeZone) : '';
  };
  const shownProcedure = template?.procedure
    ? { procedureId: template.procedure.id, number: template.procedure.publishedNumber }
    : procedure && { procedureId: procedure.id, number: procedure.number };
  const form = useForm({
    initial: {
      facilityId: edited?.facilityId ?? firstAsset?.facilityId ?? place?.facilityId ?? '',
      // A site has a field of its own.
      locationId: edited?.locationId ?? (place && place.kind !== 'Facility' ? place.id : ''),
      assetId: startAsset?.id ?? '',
      title: edited?.title ?? '',
      description: edited?.description ?? '',
      categoryId: edited?.category?.id ?? '',
      workTypeId: edited?.workType.id ?? '',
      priority: edited?.priority ?? 'None',
      dueAt: startOf('dueAt'),
      remindAt: startOf('remindAt'),
      estimateMinutes: edited?.estimateMinutes?.toString() ?? '',
      assigneeId: '',
      teamId: '',
      departmentId: firstTemplate?.department?.id ?? '',
      templateId: firstTemplate?.id ?? '',
      procedureId: '',
      ...(firstTemplate && valuesOf(firstTemplate)),
    },
    serverNames: { procedureId: 'procedure' },
    required: ['facilityId', 'title', 'description', 'workTypeId', ...(needsCategory ? ['categoryId' as const] : [])],
    submit: async (values) => {
      const wrong = Object.entries(wrongEntries.current).filter(([, isWrong]) => isWrong);
      if (wrong.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(wrong.map(([name]) => [name, ['invalid']])));
      }

      const unclear: TimeField[] = [];
      // An unchanged time goes back as it came, because the field knows no seconds.
      const instantIn = (name: TimeField) => {
        if (edited && values[name] === startOf(name)) {
          return edited[name];
        }

        const instant = values[name] ? onlyInstantOf(values[name], zoneOf(values.facilityId)) : null;
        if (values[name] && instant === null) {
          unclear.push(name);
        }

        return instant;
      };
      const dueAt = instantIn('dueAt');
      const remindAt = instantIn('remindAt');
      if (unclear.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(unclear.map((name) => [name, ['clock_change']])));
      }

      await onSave({
        facilityId: values.facilityId,
        locationId: values.locationId || null,
        assetId: values.assetId || null,
        categoryId: values.categoryId || null,
        workTypeId: values.workTypeId,
        priority: oneOf(PRIORITIES, values.priority) ?? 'None',
        title: values.title.trim(),
        description: values.description.trim(),
        dueAt,
        estimateMinutes: values.estimateMinutes === '' ? null : Number(values.estimateMinutes),
        remindAt,
        assignment: { assigneeId: values.assigneeId || null, teamId: values.teamId || null, departmentId: values.departmentId || null },
        ...(values.templateId && { templateId: values.templateId }),
        // The version that the person has seen, also with a template. A newer one that comes in between does not slip in.
        ...(shownProcedure && { procedure: shownProcedure }),
        ...(!edited && creation.body),
      });
    },
  });
  const creation = useCreationConditions(edited ? '' : form.values.workTypeId);
  const target = useTarget(form.set, { person: null, team: null, department: departmentOf(firstTemplate) });
  const site = form.values.facilityId;
  /** What another site has cleared. */
  const [lost, setLost] = useState<string[]>([]);
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  // Place, asset and people belong to the site.
  const changeSite = (value: string) => {
    const { locationId, assetId, assigneeId, teamId } = form.values;
    const held = [
      [assetId, 'requests.asset'], [locationId, 'assets.location'], [assigneeId, 'approvals.person'], [teamId, 'approvals.team'],
    ] as const;
    setLost(held.filter(([chosen]) => chosen).map(([, label]) => t(label)));
    form.set('facilityId', value);
    form.set('locationId', '');
    form.set('assetId', '');
    setAsset(null);
    target.clear();
    // A department belongs to the whole organization, so the one of the template stays.
    if (template?.department) {
      target.chooseDepartment(departmentOf(template));
    }
  };
  const chooseAsset = (next: Entry | null) => {
    setAsset(next);
    form.set('assetId', next?.id ?? '');
    if (next) {
      // The place chosen before belongs to the work before. The server takes the place of the asset.
      form.set('locationId', '');
    }
  };
  const chooseProcedure = (next: ProcedureEntry | null) => {
    setProcedure(next);
    form.set('procedureId', next?.id ?? '');
  };
  const chooseTemplate = (next: WorkOrderTemplateItem | null) => {
    setTemplate(next);
    form.set('templateId', next?.id ?? '');
    // A refusal of the procedure spoke about the template before this one.
    form.set('procedureId', procedure?.id ?? '');
    if (!next) {
      return;
    }

    setType(typeOf(next));
    const values = valuesOf(next);
    for (const name of ['title', 'description', 'workTypeId', 'priority', 'estimateMinutes'] as const) {
      form.set(name, values[name]);
    }

    wrongEntries.current.estimateMinutes = false;
    if (next.department) {
      target.chooseDepartment(departmentOf(next));
    }

    // The server refuses another procedure beside the one of the template.
    if (next.procedure) {
      chooseProcedure(null);
    }
  };
  // The procedure of a template has no field of its own.
  const templateStatus = form.field('templateId').status ?? (template?.procedure ? form.field('procedureId').status : undefined);
  const { title, description, workTypeId, priority, estimateMinutes } = form.values;
  const isFilled = [title, description, workTypeId, estimateMinutes].some((text) => text.trim() !== '') || priority !== 'None'
    || procedure !== null || target.team !== null || target.department !== null;
  const location = form.field('locationId');
  const timeInput = (name: TimeField, label: string, description?: string) => {
    const { value, status } = form.field(name);
    return (
      <DateAndTimeInput
        label={label}
        {...(description && { description })}
        value={value}
        onChange={(next) => form.set(name, next)}
        onEntryErrorChange={(error) => {
          wrongEntries.current[name] = error !== null;
        }}
        hasClear
        {...(status && { status })}
      />
    );
  };
  const { value: estimate, ...estimateField } = form.field('estimateMinutes');
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved || (isExtraUnsaved && !form.isPending)} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? (
          <ConfirmButton label={t('common.reload')} question={t('workOrders.reloadQuestion')} onConfirm={onReload} />
        ) : undefined}
      />
      <form {...form.formProps}>
        <VStack gap={6}>
          {extra}
          {!edited && (
            <SettingsGroup title={t('templates.start')} help={t('templates.startHelp')}>
              <TemplateField value={template} isFilled={isFilled} onChange={chooseTemplate} status={templateStatus} />
              {template?.procedure
                ? (
                  <Text color={template.procedure.isActive ? 'secondary' : 'primary'}>
                    {t(template.procedure.isActive ? 'workProcedure.withTemplate' : 'workProcedure.archivedWithTemplate', {
                      name: template.procedure.title, number: template.procedure.publishedNumber,
                    })}
                  </Text>
                )
                : <ProcedurePicker value={procedure} onChange={chooseProcedure} status={form.field('procedureId').status} />}
            </SettingsGroup>
          )}
          <SettingsGroup title={t('requests.where')} help={t(edited ? 'workOrders.siteStays' : 'workOrders.whereHelp')}>
            {!edited && (
              <Selector
                {...form.field('facilityId')}
                label={t('members.site')}
                placeholder={t('common.choose')}
                options={sites.map((item) => namedOption(t, item))}
                onChange={changeSite}
                hasSearch
              />
            )}
            {lost.length > 0 && (
              <Banner role="status" status="info" container="card" title={t('requests.entriesLost', { fields: lost.join(', ') })} />
            )}
            {site && (
              <>
                <AssetPicker
                  label={t('requests.asset')}
                  placeholder={t('workOrders.noAsset')}
                  site={site}
                  value={asset}
                  onChange={chooseAsset}
                  status={form.field('assetId').status}
                />
                <Selector
                  {...location}
                  label={t('assets.location')}
                  value={location.value || null}
                  placeholder={t(asset ? 'workOrders.placeOfAsset' : 'assets.inSite')}
                  options={placesIn(t, tree, site, edited?.locationId ?? null)}
                  onChange={(value) => form.set('locationId', value ?? '')}
                  hasClear
                  hasSearch
                />
              </>
            )}
          </SettingsGroup>
          <SettingsGroup title={t('workOrders.what')}>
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
            <RequestCategoryPicker
              value={category}
              onChange={(next) => {
                setCategory(next);
                form.set('categoryId', next?.id ?? '');
              }}
              status={form.field('categoryId').status}
              isRequired={needsCategory}
            />
          </SettingsGroup>
          <SettingsGroup title={t('workOrders.planning')}>
            <Selector
              {...form.field('priority')}
              label={t('requestCategories.priority')}
              options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
            />
            {timeInput('dueAt', t('workOrders.due'), site && t('workOrders.dueHelp', { zone: zoneOf(site) }))}
            {/* Without limits here: the field would change a number out of range by itself, and the server says what is allowed. */}
            <NumberInput
              {...estimateField}
              label={t('workOrders.estimate')}
              units={t('workOrders.minutes')}
              value={estimate === '' ? null : Number(estimate)}
              onChange={(value) => form.set('estimateMinutes', value?.toString() ?? '')}
              onEntryErrorChange={(error) => {
                wrongEntries.current.estimateMinutes = error !== null;
              }}
              isIntegerOnly
              hasClear
            />
            {timeInput('remindAt', t('workOrders.remind'), t('workOrders.remindHelp'))}
          </SettingsGroup>
          {!edited && site && (
            <SettingsGroup title={t('workOrders.who')} help={t('workOrders.whoHelp')}>
              <TargetFields target={target} field={form.field} site={site} />
            </SettingsGroup>
          )}
          <CreationConditions creation={creation} error={form.error} />
          <HStack>
            <Button
              type="submit" variant="primary" label={saveLabel ?? t(edited ? 'common.save' : 'workOrders.create')}
              isLoading={form.isPending} isDisabled={isLocked}
            />
          </HStack>
        </VStack>
      </form>
    </>
  );
}
