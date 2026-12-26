import { Button } from '@astryxdesign/core/Button';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { AssetPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, useOrgId, type Entry } from '../assets/assets';
import { readDays } from '../calendars/calendars';
import type { LocationItem } from '../locations/locations';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { procedureLabel } from '../procedures/procedures';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { TargetFields } from '../workOrders/TargetFields';
import { minuteOf, RECURRENCE_UNITS, timeOf } from '../workOrders/repetition';
import { useTarget } from '../workOrders/useTarget';
import { ArchivedProcedure } from './ArchivedProcedure';
import { PreviewTable } from './PreviewTable';
import { newestRevision, type PlanDetails, type PlanPreview, type PlanTerms } from './maintenance';

const BAD_REQUEST = 400;
const FIRST_HOUR = '08:00';
const MONTHS = Array.from({ length: 12 }, (_, index) => String(index + 1));

const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;
const refused = (fields: Record<string, string[]>) => new ApiError(BAD_REQUEST, 'validation.failed', fields);
const entryOf = (one: { id: string; name: string } | null | undefined): Entry | null => (one ? { id: one.id, label: one.name } : null);

/** What decides about the days of a plan. A change of it needs a reason. */
const datesOf = ({ unit, every, startsOn, endsOn, localMinute, timeZone, months, skippedDays }: PlanTerms) => (
  JSON.stringify([unit, every, startsOn, endsOn, localMinute, timeZone, months, [...skippedDays].sort()])
);

interface Props {
  tree: LocationItem[];
  /** The plan that is being changed. It keeps its asset. */
  edited?: PlanDetails;
  /** The asset that a new plan starts with. */
  asset?: { id: string; code: string; name: string; facilityId: string; isSample: boolean } | null;
  onSave: (assetId: string, terms: PlanTerms, reason: string | null) => Promise<unknown>;
  onReload?: () => void;
}

/** A new plan, or the next version of an existing one. Nothing counts before it is published. */
export function PlanForm({ tree, edited, asset: firstAsset = null, onSave, onReload }: Props) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const account = useSignedIn();
  const start = edited ? newestRevision(edited) : null;
  const terms = start?.terms;
  const startAsset = edited?.asset ?? firstAsset;
  const startSite = edited?.facilityId ?? firstAsset?.facilityId ?? '';
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? account.organization.timeZone;
  const [asset, setAsset] = useState<Entry | null>(startAsset && assetEntry(t, startAsset));
  const [category, setCategory] = useState(entryOf(start?.category));
  const [type, setType] = useState<Entry | null>(start ? { id: start.workType.id, label: typeName(t, start.workType) } : null);
  const [procedure, setProcedure] = useState<Entry | null>(start?.procedure ? { id: start.procedure.id, label: procedureLabel(start.procedure) } : null);
  const [preview, setPreview] = useState<{ values: object; answer: PlanPreview } | null>(null);
  // Two buttons send the same form. The one that was pressed says what happens with it.
  const isPreview = useRef(false);
  // An input keeps a text that it cannot read to itself, so the form would send the value before it.
  const wrongEntries = useRef<Record<string, boolean>>({});
  const watch = (name: string) => (error: object | null) => {
    wrongEntries.current[name] = error !== null;
  };

  const form = useForm({
    initial: {
      facilityId: startSite,
      assetId: startAsset?.id ?? '',
      title: terms?.title ?? '',
      description: terms?.description ?? '',
      workTypeId: terms?.workTypeId ?? '',
      categoryId: terms?.categoryId ?? '',
      procedureId: terms?.procedureId ?? '',
      priority: terms?.priority ?? 'None',
      estimateMinutes: terms?.estimateMinutes.toString() ?? '',
      assigneeId: terms?.assigneeId ?? '',
      teamId: terms?.teamId ?? '',
      departmentId: terms?.departmentId ?? '',
      unit: terms?.unit ?? 'Month',
      every: terms?.every.toString() ?? '1',
      startsOn: terms?.startsOn ?? '',
      localMinute: terms ? timeOf(terms.localMinute) : FIRST_HOUR,
      endsOn: terms?.endsOn ?? '',
      timeZone: terms?.timeZone ?? zoneOf(startSite),
      months: terms?.months.join() ?? '',
      skippedDays: terms?.skippedDays.join('\n') ?? '',
      warningDays: terms?.warningDays.toString() ?? '0',
      reason: '',
    },
    required: [
      'facilityId', 'assetId', 'title', 'description', 'workTypeId', 'categoryId', 'estimateMinutes', 'unit', 'every', 'startsOn',
      'localMinute', 'timeZone', 'warningDays',
    ],
    submit: async (values) => {
      const wrong = Object.keys(wrongEntries.current).filter((name) => wrongEntries.current[name]);
      const skippedDays = readDays(values.skippedDays);
      const localMinute = minuteOf(values.localMinute);
      if (wrong.length > 0 || skippedDays === null || localMinute === null) {
        throw refused({
          ...Object.fromEntries(wrong.map((name) => [name, ['invalid']])),
          ...(skippedDays === null && { skippedDays: ['calendar.wrong_holidays'] }),
          ...(localMinute === null && { localMinute: ['invalid'] }),
        });
      }

      const next: PlanTerms = {
        title: values.title.trim(),
        description: values.description.trim(),
        workTypeId: values.workTypeId,
        categoryId: values.categoryId,
        priority: oneOf(PRIORITIES, values.priority) ?? 'None',
        estimateMinutes: Number(values.estimateMinutes),
        assigneeId: values.assigneeId || null,
        teamId: values.teamId || null,
        departmentId: values.departmentId || null,
        unit: oneOf(RECURRENCE_UNITS, values.unit) ?? 'Month',
        every: Number(values.every),
        startsOn: values.startsOn,
        endsOn: values.endsOn || null,
        localMinute,
        timeZone: values.timeZone,
        months: values.months ? values.months.split(',').map(Number) : [],
        skippedDays,
        warningDays: Number(values.warningDays),
        procedureId: values.procedureId || null,
      };
      if (isPreview.current) {
        // The days do not depend on the procedure. The server would refuse the archived one that a published plan keeps.
        const body = { assetId: values.assetId, terms: { ...next, procedureId: null } };
        const answer = await unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans/preview', { params: { path: { orgId } }, body }));
        setPreview({ values, answer });
        return;
      }

      const reason = values.reason.trim();
      if (terms && reason === '' && datesOf(terms) !== datesOf(next)) {
        throw refused({ reason: ['required'] });
      }

      await onSave(values.assetId, next, reason || null);
    },
  });
  const target = useTarget(form.set, {
    person: entryOf(start?.maintainer.assignee), team: entryOf(start?.maintainer.team), department: entryOf(start?.maintainer.department),
  });
  const { facilityId: site, months } = form.values;
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  // Asset and people belong to the site, and its clocks count.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('timeZone', zoneOf(value));
    form.set('assetId', '');
    setAsset(null);
    target.clear();
  };
  const chosen = months ? months.split(',') : [];
  const monthName = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  const number = (name: 'estimateMinutes' | 'every' | 'warningDays') => {
    const { value, ...field } = form.field(name);
    return {
      ...field,
      value: value === '' ? null : Number(value),
      onChange: (next: number | null | undefined) => form.set(name, next?.toString() ?? ''),
      onEntryErrorChange: watch(name),
      isIntegerOnly: true,
      hasClear: true,
    } as const;
  };
  const { status: procedureStatus } = form.field('procedureId');
  const { htmlName: _name, value: time, onChange: changeTime, ...timeField } = form.field('localMinute');
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('requests.where')} help={t(edited ? 'maintenance.assetStays' : 'maintenance.whereHelp')}>
            {edited && <Text>{asset?.label}</Text>}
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
            {!edited && site && (
              <AssetPicker
                label={t('requests.asset')}
                placeholder={t('common.choose')}
                site={site}
                value={asset}
                onChange={(next) => {
                  setAsset(next);
                  form.set('assetId', next?.id ?? '');
                }}
                status={form.field('assetId').status}
              />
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
              isRequired
            />
            <Selector
              {...form.field('priority')}
              label={t('requestCategories.priority')}
              options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
            />
            {/* Without limits here: the field would change a number out of range by itself, and the server says what is allowed. */}
            <NumberInput {...number('estimateMinutes')} label={t('workOrders.estimate')} units={t('workOrders.minutes')} />
          </SettingsGroup>
          <SettingsGroup title={t('workProcedure.title')} help={t('maintenance.procedureHelp')}>
            <ProcedurePicker
              value={procedure}
              onChange={(next) => {
                setProcedure(next);
                form.set('procedureId', next?.id ?? '');
              }}
              status={procedureStatus && { ...procedureStatus, message: t('maintenance.procedureGone') }}
            />
            {procedure && procedure.id === edited?.current?.procedure?.id && <ArchivedProcedure id={procedure.id} />}
          </SettingsGroup>
          {site && (
            <SettingsGroup title={t('maintenance.maintainer')} help={t('maintenance.maintainerHelp')}>
              <TargetFields target={target} field={form.field} site={site} />
            </SettingsGroup>
          )}
          <SettingsGroup title={t('maintenance.dates')} help={t('maintenance.datesHelp')}>
            <NumberInput {...number('every')} label={t('workPage.every')} />
            <Selector
              {...form.field('unit')}
              label={t('workPage.unit')}
              options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
            />
            <DayInput
              label={t('maintenance.startsOn')}
              description={t('maintenance.startsOnHelp')}
              input={form.field('startsOn')}
              onEntryErrorChange={watch('startsOn')}
            />
            <TimeInput
              label={t('workPage.time')}
              value={isTime(time) ? time : undefined}
              onChange={(value) => changeTime(value ?? '')}
              onEntryErrorChange={watch('localMinute')}
              {...timeField}
            />
            <Selector
              {...form.field('timeZone')}
              label={t('field.timeZone')}
              options={[...new Set([form.values.timeZone, ...Intl.supportedValuesOf('timeZone')])]}
              hasSearch
            />
            <DayInput
              label={t('workPage.endsOn')}
              description={t('workPage.endsOnHelp')}
              input={form.field('endsOn')}
              onEntryErrorChange={watch('endsOn')}
            />
          </SettingsGroup>
          <SettingsGroup title={t('maintenance.exceptions')} help={t('maintenance.exceptionsHelp')}>
            <MultiSelector
              label={t('maintenance.months')}
              placeholder={t('maintenance.everyMonth')}
              options={MONTHS.map((value) => ({ value, label: monthName.format(new Date(Date.UTC(2000, Number(value) - 1))) }))}
              value={chosen}
              onChange={(next) => form.set('months', MONTHS.filter((one) => next.includes(one)).join())}
              triggerDisplay="labels"
            />
            <TextArea
              {...form.field('skippedDays')}
              label={t('maintenance.skippedDays')}
              description={t('calendars.holidaysHelp')}
              hasSpellCheck={false}
            />
          </SettingsGroup>
          <SettingsGroup title={t('maintenance.warning')} help={t('maintenance.warningHelp')}>
            <NumberInput {...number('warningDays')} label={t('maintenance.warningDays')} units={t('workPage.unitDay')} />
          </SettingsGroup>
          {edited && (
            <SettingsGroup title={t('approvals.reason')} help={t('maintenance.reasonHelp')}>
              <TextArea {...form.field('reason')} label={t('approvals.reason')} />
            </SettingsGroup>
          )}
          <HStack gap={2} wrap="wrap">
            <Button
              type="submit"
              variant="primary"
              label={t('maintenance.save')}
              isLoading={form.isPending}
              onClick={() => {
                isPreview.current = false;
              }}
            />
            <Button
              type="submit"
              label={t('maintenance.showPreview')}
              isLoading={form.isPending}
              onClick={() => {
                isPreview.current = true;
              }}
            />
          </HStack>
        </VStack>
      </form>
      {preview && <PreviewTable preview={preview.answer} isOld={preview.values !== form.values} />}
    </>
  );
}
