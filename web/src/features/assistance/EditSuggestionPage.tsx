import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ReloadButton } from '../../shell/ReloadButton';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { clockTime, onlyInstantOf } from '../../shell/zonedTime';
import { AssetPicker, DepartmentPicker } from '../assets/RecordPicker';
import { oneOf, type Entry } from '../assets/assets';
import { placesIn, useLocationTree, type LocationItem } from '../locations/locations';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { changeOf, suggestionAddress, useChangeSuggestion, useSuggestion, type SuggestionItem } from './suggestions';

const BAD_REQUEST = 400;

function CorrectForm({ item, tree, onReload }: { item: SuggestionItem; tree: LocationItem[]; onReload: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const change = useChangeSuggestion(item.id);
  const [start] = useState(() => changeOf(item));
  const entry = (name: string): Entry | null => {
    const field = item.fields.find((one) => one.name === name);
    return field?.value ? { id: field.value, label: field.label ?? field.value } : null;
  };
  const [type, setType] = useState(() => {
    const first = entry('workTypeId');
    return first && { ...first, label: typeName(t, { key: first.label, name: first.label }) };
  });
  const [category, setCategory] = useState(() => entry('categoryId'));
  const [asset, setAsset] = useState(() => entry('assetId'));
  const [department, setDepartment] = useState(() => entry('departmentId'));
  const wrongEntries = useRef({ estimateMinutes: false, dueAt: false });
  const zone = tree.find(({ id }) => id === item.facilityId)?.timeZone ?? 'UTC';
  const firstDue = start.dueAt ? clockTime(start.dueAt, zone) : '';
  const form = useForm({
    initial: {
      title: start.title ?? '', workTypeId: start.workTypeId ?? '', categoryId: start.categoryId ?? '', priority: start.priority ?? '',
      summary: start.summary ?? '', symptom: start.symptom ?? '', steps: start.steps ?? '', assetId: start.assetId ?? '',
      locationId: start.locationId ?? '', departmentId: start.departmentId ?? '', estimateMinutes: start.estimateMinutes?.toString() ?? '', dueAt: firstDue,
    },
    submit: async (values) => {
      const wrong = Object.entries(wrongEntries.current).filter(([, isWrong]) => isWrong).map(([name]) => [name, ['invalid']] as const);
      if (wrong.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(wrong));
      }

      // An unchanged time goes back as it came, because the field knows no seconds.
      const isSameDue = values.dueAt === firstDue;
      const dueAt = values.dueAt && !isSameDue ? onlyInstantOf(values.dueAt, zone) : null;
      if (values.dueAt && !isSameDue && dueAt === null) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { dueAt: ['clock_change'] });
      }

      const assetId = values.assetId || null;
      await change({
        version: start.version, title: values.title.trim() || null, workTypeId: values.workTypeId || null, categoryId: values.categoryId || null,
        priority: oneOf(PRIORITIES, values.priority), summary: values.summary.trim() || null, symptom: values.symptom.trim() || null,
        steps: values.steps.trim() || null, assetId, locationId: values.locationId || null, departmentId: values.departmentId || null,
        estimateMinutes: values.estimateMinutes ? Number(values.estimateMinutes) : null, dueAt: isSameDue ? start.dueAt : dueAt,
        // Another asset is a decision of this person. The same one stays as sure as it was.
        isAssetDecided: start.isAssetDecided || assetId !== start.assetId,
      });
      await navigate(suggestionAddress(item.id));
    },
  });
  const chooseAsset = (next: Entry | null) => {
    setAsset(next);
    form.set('assetId', next?.id ?? '');
    // The place chosen before belongs to the asset before. The server takes the place of the new one.
    form.set('locationId', '');
  };
  const location = form.field('locationId');
  const due = form.field('dueAt');
  const { value: estimate, ...estimateField } = form.field('estimateMinutes');
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error} endContent={isConflict(form.error) ? <ReloadButton isUnsaved={form.isUnsaved} onReload={onReload} /> : undefined}
      />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('suggestions.work')} help={t('suggestions.correctHelp')}>
            <TextInput {...form.field('title')} label={t('requests.subject')} />
            <TextArea {...form.field('summary')} label={t('suggestions.summary')} />
            <TextArea {...form.field('steps')} label={t('suggestions.steps')} />
            <WorkTypePicker
              value={type}
              onChange={(next) => {
                setType(next);
                form.set('workTypeId', next?.id ?? '');
              }}
              status={form.field('workTypeId').status}
            />
            <Selector
              {...form.field('priority')} label={t('requestCategories.priority')} placeholder={t('common.choose')}
              options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
            />
          </SettingsGroup>
          <SettingsGroup title={t('suggestions.fault')} help={t('suggestions.faultHelp')}>
            <TextArea {...form.field('symptom')} label={t('suggestions.symptom')} />
            <RequestCategoryPicker
              value={category}
              onChange={(next) => {
                setCategory(next);
                form.set('categoryId', next?.id ?? '');
              }}
              status={form.field('categoryId').status}
              isRequired={false}
            />
          </SettingsGroup>
          <SettingsGroup title={t('requests.where')}>
            <AssetPicker
              label={t('requests.asset')} placeholder={t('workOrders.noAsset')} site={item.facilityId} value={asset} onChange={chooseAsset}
              status={form.field('assetId').status}
            />
            <Selector
              {...location} label={t('assets.location')} value={location.value || null}
              placeholder={t(asset ? 'workOrders.placeOfAsset' : 'assets.inSite')}
              options={placesIn(t, tree, item.facilityId, start.locationId)} onChange={(value) => form.set('locationId', value ?? '')} hasClear hasSearch
            />
            <DepartmentPicker
              value={department}
              onChange={(next) => {
                setDepartment(next);
                form.set('departmentId', next?.id ?? '');
              }}
              status={form.field('departmentId').status}
            />
          </SettingsGroup>
          <SettingsGroup title={t('suggestions.time')}>
            <NumberInput
              {...estimateField} label={t('workOrders.estimate')} units={t('workOrders.minutes')} isIntegerOnly hasClear
              value={estimate ? Number(estimate) : null} onChange={(value) => form.set('estimateMinutes', value?.toString() ?? '')}
              onEntryErrorChange={(error) => {
                wrongEntries.current.estimateMinutes = error !== null;
              }}
            />
            <DateAndTimeInput
              label={t('workOrders.due')} description={t('workOrders.dueHelp', { zone })} value={due.value} onChange={(next) => form.set('dueAt', next)}
              onEntryErrorChange={(error) => {
                wrongEntries.current.dueAt = error !== null;
              }}
              hasClear {...(due.status && { status: due.status })}
            />
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}

/** Corrects the draft before the decision. What a person writes counts as theirs from then on. */
export default function EditSuggestionPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const suggestion = useSuggestion(id);
  const tree = useLocationTree();
  const error = suggestion.error ?? tree.error;
  const item = suggestion.data;
  const [round, setRound] = useState(0);
  const reload = async () => {
    await suggestion.refetch();
    setRound((last) => last + 1);
  };
  return (
    <Page title={t('suggestions.correctTitle')} actions={<Link href={suggestionAddress(id)}>{t('suggestions.back')}</Link>}>
      <ProblemBanner error={error} />
      {(!item || !tree.data) && !error && <Spinner label={t('common.loading')} />}
      {item && item.state !== 'Open' && <Text>{t('suggestions.alreadyDecided')}</Text>}
      {item?.state === 'Open' && tree.data && <CorrectForm key={round} item={item} tree={tree.data} onReload={() => void reload()} />}
    </Page>
  );
}
