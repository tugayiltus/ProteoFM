import { Button } from '@astryxdesign/core/Button';
import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { clockTime, isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { AssetPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, type Entry } from '../assets/assets';
import { placesIn, type LocationItem } from '../locations/locations';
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

interface Props {
  tree: LocationItem[];
  /** The work order that is being changed. It keeps its site, and whoever has the work keeps it. */
  edited?: WorkOrderDetails;
  /** The asset that new work starts with. */
  asset?: { id: string; code: string; name: string; facilityId: string; isSample: boolean } | null;
  /** The place that new work without an asset starts with. */
  place?: Pick<LocationItem, 'id' | 'kind' | 'facilityId'> | null;
  onSave: (input: NewWorkOrder) => Promise<unknown>;
  onReload?: () => void;
}

/** A new or an existing work order. */
export function WorkOrderForm({ tree, edited, asset: firstAsset = null, place = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const startAsset = edited ? edited.asset : firstAsset;
  const [asset, setAsset] = useState<Entry | null>(startAsset && assetEntry(t, startAsset));
  const [category, setCategory] = useState<Entry | null>(edited?.category ? { id: edited.category.id, label: edited.category.name } : null);
  const [type, setType] = useState<Entry | null>(edited ? { id: edited.workType.id, label: typeName(t, edited.workType) } : null);
  // These fields keep a text that is no value to themselves, so the form would send the value before it.
  const wrongEntries = useRef({ dueAt: false, remindAt: false, estimateMinutes: false });
  // The person who asked chose a category, so one stays.
  const needsCategory = edited?.isRequest === true;
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? edited?.timeZone ?? account.organization.timeZone;
  const startOf = (name: TimeField) => {
    const instant = edited?.[name];
    return edited && instant ? clockTime(instant, edited.timeZone) : '';
  };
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
      departmentId: '',
    },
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
      });
    },
  });
  const target = useTarget(form.set);
  const site = form.values.facilityId;
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  // Place, asset and people belong to the site.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('locationId', '');
    form.set('assetId', '');
    setAsset(null);
    target.clear();
  };
  const chooseAsset = (next: Entry | null) => {
    setAsset(next);
    form.set('assetId', next?.id ?? '');
    if (next) {
      // The place chosen before belongs to the work before. The server takes the place of the asset.
      form.set('locationId', '');
    }
  };
  const fillFrom = (template: WorkOrderTemplateItem) => {
    // An inactive type takes no new work, so the person chooses another one.
    const next = template.workType.isActive ? { id: template.workType.id, label: typeName(t, template.workType) } : null;
    setType(next);
    form.set('workTypeId', next?.id ?? '');
    form.set('title', template.title);
    form.set('description', template.description);
    form.set('priority', template.priority);
    form.set('estimateMinutes', template.estimateMinutes?.toString() ?? '');
    wrongEntries.current.estimateMinutes = false;
  };
  const { title, description, workTypeId, priority, estimateMinutes } = form.values;
  const isFilled = [title, description, workTypeId, estimateMinutes].some((text) => text.trim() !== '') || priority !== 'None';
  const location = form.field('locationId');
  const timeInput = (name: TimeField, label: string, description?: string) => {
    const { value, status } = form.field(name);
    return (
      <DateTimeInput
        label={label}
        {...(description && { description })}
        value={isClockTime(value) ? value : undefined}
        onChange={(next) => form.set(name, next ?? '')}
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
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <form {...form.formProps}>
        <VStack gap={6}>
          {!edited && (
            <SettingsGroup title={t('templates.start')} help={t('templates.startHelp')}>
              <TemplateField isFilled={isFilled} onFill={fillFrom} />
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
          <HStack>
            <Button type="submit" variant="primary" label={t(edited ? 'common.save' : 'workOrders.create')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}
