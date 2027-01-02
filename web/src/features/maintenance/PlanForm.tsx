import { Button } from '@astryxdesign/core/Button';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, useOrgId, type Entry } from '../assets/assets';
import type { LocationItem } from '../locations/locations';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { procedureLabel } from '../procedures/procedures';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { TargetFields } from '../workOrders/TargetFields';
import { useTarget } from '../workOrders/useTarget';
import { ArchivedProcedure } from './ArchivedProcedure';
import { PreviewTable } from './PreviewTable';
import { ScheduleFields } from './ScheduleFields';
import { newestRevision, type PlanDetails, type PlanPreview, type PlanTerms } from './maintenance';
import { numberInput, readSchedule, refused, REQUIRED_SCHEDULE, scheduleValues, useWrongEntries } from './schedule';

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
  /** Starts again from the current state after another person has changed it. */
  onReload?: () => Promise<unknown>;
}

/** A new plan, or the next version of an existing one. Nothing counts before it is published. */
export function PlanForm({ tree, edited, asset: firstAsset = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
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
  const [reset, setReset] = useState<string[]>([]);
  const [preview, setPreview] = useState<{ values: object; answer: PlanPreview } | null>(null);
  // Two buttons send the same form. The one that was pressed says what happens with it.
  const isPreview = useRef(false);
  const [isPreviewing, setIsPreviewing] = useState(false);
  const entries = useWrongEntries();
  const { watch } = entries;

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
      ...scheduleValues(terms, zoneOf(startSite)),
      warningDays: terms?.warningDays.toString() ?? '0',
      reason: '',
    },
    required: [
      'facilityId', 'assetId', 'title', 'description', 'workTypeId', 'categoryId', 'estimateMinutes', 'warningDays',
      ...REQUIRED_SCHEDULE,
    ],
    submit: async (values) => {
      const schedule = readSchedule(values, entries.names());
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
        ...schedule,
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
  const { facilityId: site } = form.values;
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  // Asset and people belong to the site, and its clocks count.
  const changeSite = (value: string) => {
    setReset([
      ...(asset ? [t('requests.asset')] : []),
      ...(target.person ? [t('approvals.person')] : []),
      ...(target.team ? [t('approvals.team')] : []),
      ...(target.department ? [t('departments.department')] : []),
      ...(site && form.values.timeZone !== zoneOf(value) ? [t('field.timeZone')] : []),
    ]);
    form.set('facilityId', value);
    form.set('timeZone', zoneOf(value));
    form.set('assetId', '');
    setAsset(null);
    target.clear();
  };
  const number = (name: 'estimateMinutes' | 'warningDays') => numberInput({ field: form.field, set: form.set, watch, name });
  const { status: procedureStatus } = form.field('procedureId');
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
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
                description={reset.length > 0 ? t('assets.resetWithSite', { fields: reset.join(', ') }) : undefined}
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
                isRequired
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
          <ScheduleFields
            field={form.field}
            set={form.set}
            watch={watch}
            texts={{
              title: t('maintenance.dates'),
              help: t('maintenance.datesHelp'),
              startsOnHelp: t('maintenance.startsOnHelp'),
              endsOnHelp: t('workPage.endsOnHelp'),
              exceptionsHelp: t('maintenance.exceptionsHelp'),
            }}
          />
          <SettingsGroup title={t('maintenance.warning')} help={t('maintenance.warningHelp')}>
            <NumberInput {...number('warningDays')} label={t('maintenance.warningDays')} units={t('workPage.unitDay')} />
          </SettingsGroup>
          {edited && (
            <SettingsGroup title={t('approvals.reason')} help={t('maintenance.reasonHelp')}>
              <TextArea {...form.field('reason')} label={t('approvals.reason')} />
            </SettingsGroup>
          )}
          <ProblemBanner
            error={form.error}
            endContent={onReload && isConflict(form.error)
              ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} />
              : undefined}
          />
          <Unconfirmed error={form.error} />
          <HStack gap={2} wrap="wrap">
            <Button
              type="submit"
              variant="primary"
              label={t('maintenance.save')}
              isLoading={form.isPending && !isPreviewing}
              onClick={() => {
                isPreview.current = false;
                setIsPreviewing(false);
              }}
            />
            <Button
              type="submit"
              label={t('maintenance.showPreview')}
              isLoading={form.isPending && isPreviewing}
              onClick={() => {
                isPreview.current = true;
                setIsPreviewing(true);
              }}
            />
          </HStack>
        </VStack>
      </form>
      {preview && <PreviewTable preview={preview.answer} isOld={preview.values !== form.values} />}
    </>
  );
}
