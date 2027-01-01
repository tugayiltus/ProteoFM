import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { focusFirstWrong, useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import type { AttributeItem, CategoryItem } from '../categories/categories';
import { placesIn, type LocationItem } from '../locations/locations';
import { refused, useWrongEntries } from '../maintenance/schedule';
import type { PersonItem } from '../members/PeoplePicker';
import { AttributeField } from './AttributeFields';
import { CategoryPicker } from './CategoryPicker';
import { DayInput } from './DayInput';
import { PersonField } from './PersonField';
import { DepartmentPicker, ParentPicker } from './RecordPicker';
import { assetEntry, attributeName, CRITICALITIES, oneOf, type AssetDetails, type AssetInput, type AttributeName, type Entry } from './assets';
import { useWriteValue } from './useWriteValue';

const PEOPLE = ['responsible', 'maintainer', 'inspector'] as const;
type Task = (typeof PEOPLE)[number];

type OperatingState = 'operatingStatus' | 'operatingStatusSince' | 'operatingStatusSource' | 'operatingStatusReason';
export type AssetStart = Omit<AssetDetails, 'version' | 'isActive' | OperatingState | 'path' | 'timeZone' | 'categoryName' | 'id' | 'isSample'>;

type FixedName = 'name' | 'code' | 'categoryId' | 'facilityId' | 'locationId' | 'parentId' | 'brand' | 'model' | 'serialNumber' | 'criticality'
  | 'installedOn' | 'warrantyStartsOn' | 'warrantyEndsOn' | 'departmentId' | `${Task}Id`;
type FieldName = FixedName | AttributeName;

interface Props {
  start: AssetStart;
  /** The category of the start, with its fields. */
  category: CategoryItem | null;
  tree: LocationItem[];
  /** The asset that is being edited. It keeps its site, and the values of its earlier categories. */
  editedId?: string;
  onSave: (input: AssetInput, site: string) => Promise<unknown>;
  /** Starts again from the current state after another person has changed it. */
  onReload?: () => Promise<unknown>;
}

/** The card of a new or an existing asset. */
export function AssetForm({ start, category: firstCategory, tree, editedId, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const write = useWriteValue();
  const account = useSignedIn();
  const formId = useId();
  const [category, setCategory] = useState(firstCategory);
  const [reset, setReset] = useState<string[]>([]);
  const card = useRef<HTMLElement>(null);
  const [seen, setSeen] = useState<Pick<AttributeItem, 'id' | 'label' | 'type' | 'unit'>[]>(
    start.attributes.map(({ definitionId, label, type, unit }) => ({ id: definitionId, label, type, unit })),
  );
  const [parent, setParent] = useState<Entry | null>(start.parent && assetEntry(t, start.parent));
  const [department, setDepartment] = useState<Entry | null>(
    start.departmentId ? { id: start.departmentId, label: start.departmentName ?? '' } : null,
  );
  const [people, setPeople] = useState<Record<Task, PersonItem | null>>(
    { responsible: start.responsible, maintainer: start.maintainer, inspector: start.inspector },
  );
  const fields = category?.attributes.filter(({ isActive }) => isActive) ?? [];
  const [initial] = useState((): Record<FieldName, string> => ({
    name: start.name, code: start.code, categoryId: start.categoryId, facilityId: start.facilityId, locationId: start.locationId ?? '',
    parentId: start.parent?.id ?? '', brand: start.brand ?? '', model: start.model ?? '', serialNumber: start.serialNumber ?? '',
    criticality: start.criticality, installedOn: start.installedOn ?? '', warrantyStartsOn: start.warrantyStartsOn ?? '',
    warrantyEndsOn: start.warrantyEndsOn ?? '', departmentId: start.departmentId ?? '', responsibleId: start.responsible?.id ?? '',
    maintainerId: start.maintainer?.id ?? '', inspectorId: start.inspector?.id ?? '',
    ...Object.fromEntries([...start.attributes, ...start.otherAttributes]
      .map(({ definitionId, value }) => [attributeName(definitionId), value])) as Record<AttributeName, string>,
  }));
  const wrong = useWrongEntries();
  const form = useForm<FieldName>({
    initial,
    required: ['name', 'code', 'categoryId', 'facilityId', ...fields.filter(({ isRequired }) => isRequired).map(({ id }) => attributeName(id))],
    submit: async (values) => {
      const names = wrong.names();
      if (names.length > 0) {
        throw refused(Object.fromEntries(names.map((one) => [one, ['invalid']])));
      }

      await onSave({
        code: values.code.trim(),
        name: values.name.trim(),
        categoryId: values.categoryId,
        brand: values.brand.trim() || null,
        model: values.model.trim() || null,
        serialNumber: values.serialNumber.trim() || null,
        locationId: values.locationId || null,
        parentId: values.parentId || null,
        criticality: oneOf(CRITICALITIES, values.criticality) ?? start.criticality,
        installedOn: values.installedOn || null,
        warrantyStartsOn: values.warrantyStartsOn || null,
        warrantyEndsOn: values.warrantyEndsOn || null,
        departmentId: values.departmentId || null,
        responsibleId: values.responsibleId || null,
        maintainerId: values.maintainerId || null,
        inspectorId: values.inspectorId || null,
        attributes: fields.flatMap(({ id, unit }) => {
          const value = values[attributeName(id)]?.trim();
          return value ? [{ definitionId: id, value, unit }] : [];
        }),
      }, values.facilityId);
    },
  });
  const { error } = form;
  // The department and the people stand outside the form, and a refusal can concern them alone.
  useEffect(() => {
    if (error) {
      focusFirstWrong(card.current);
    }
  }, [error]);
  const site = form.values.facilityId;
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageAssets', id));
  const fitting = new Set(fields.map(({ id }) => id));
  const left = seen.flatMap(({ id, label, type, unit }) => {
    // An existing asset keeps what is stored. A new one only has what the person typed.
    const value = editedId ? start.attributes.find(({ definitionId }) => definitionId === id)?.value : form.values[attributeName(id)];
    return fitting.has(id) || !value ? [] : [{ id, text: `${label}: ${write({ type, value, unit })}` }];
  });

  const changeCategory = (next: CategoryItem | null) => {
    if (next) {
      setSeen((known) => [...known, ...next.attributes.filter(({ id }) => !known.some((one) => one.id === id))]);
    }
    setCategory(next);
    form.set('categoryId', next?.id ?? '');
  };
  const setPerson = (task: Task, person: PersonItem | null) => {
    setPeople((current) => ({ ...current, [task]: person }));
    form.set(`${task}Id`, person?.id ?? '');
  };
  // Place, parent and people belong to the site.
  const changeSite = (id: string) => {
    setReset([
      ...(form.values.locationId ? [t('assets.location')] : []),
      ...(parent ? [t('assets.parent')] : []),
      ...PEOPLE.filter((task) => people[task]).map((task) => t(`assets.${task}`)),
    ]);
    form.set('facilityId', id);
    form.set('locationId', '');
    form.set('parentId', '');
    setParent(null);
    for (const task of PEOPLE) {
      setPerson(task, null);
    }
  };
  const reload = onReload && isConflict(form.error)
    ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} />
    : undefined;
  const location = form.field('locationId');
  return (
    <VStack gap={6} ref={card}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <form id={formId} {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('locations.details')} help={t('assets.detailsHelp')}>
            <TextInput {...form.field('name')} label={t('locations.name')} />
            <TextInput {...form.field('code')} label={t('locations.code')} hasAutoCorrect={false} />
            <TextInput {...form.field('brand')} label={t('assets.brand')} />
            <TextInput {...form.field('model')} label={t('assets.model')} />
            <TextInput {...form.field('serialNumber')} label={t('assets.serialNumber')} hasAutoCorrect={false} />
            <Selector
              {...form.field('criticality')}
              label={t('assets.criticality')}
              options={CRITICALITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
            />
          </SettingsGroup>
          <SettingsGroup title={t('assets.place')} help={t(editedId ? 'assets.siteStays' : 'assets.placeHelp')}>
            {!editedId && (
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
            {site && (
              <>
                <Selector
                  {...location}
                  label={t('assets.location')}
                  value={location.value || null}
                  placeholder={t('assets.inSite')}
                  options={placesIn(t, tree, site, start.locationId)}
                  onChange={(value) => form.set('locationId', value ?? '')}
                  hasClear
                  hasSearch
                />
                <ParentPicker
                  site={site}
                  ownId={editedId}
                  value={parent}
                  onChange={(entry) => {
                    setParent(entry);
                    form.set('parentId', entry?.id ?? '');
                  }}
                  status={form.field('parentId').status}
                />
              </>
            )}
          </SettingsGroup>
          <SettingsGroup title={t('assets.technical')} help={t('assets.technicalHelp')}>
            <CategoryPicker value={category} onChange={changeCategory} status={form.field('categoryId').status} />
            {left.length > 0 && (
              <Banner
                role="status"
                aria-label={t('assets.left')}
                status="warning"
                container="card"
                collapsible={false}
                title={t('assets.left')}
                description={t(editedId ? 'assets.leftKept' : 'assets.leftLost')}
              >
                <List aria-label={t('assets.left')} density="compact">
                  {left.map(({ id, text }) => <ListItem key={id} label={text} />)}
                </List>
              </Banner>
            )}
            {fields.map((attribute) => (
              <AttributeField
                key={attribute.id}
                attribute={attribute}
                input={form.field(attributeName(attribute.id))}
                onEntryErrorChange={wrong.watch(attributeName(attribute.id))}
              />
            ))}
          </SettingsGroup>
          <SettingsGroup title={t('assets.service')} help={t('assets.serviceHelp')}>
            <DayInput label={t('assets.installedOn')} input={form.field('installedOn')} onEntryErrorChange={wrong.watch('installedOn')} />
            <DayInput label={t('assets.warrantyStartsOn')} input={form.field('warrantyStartsOn')} onEntryErrorChange={wrong.watch('warrantyStartsOn')} />
            <DayInput label={t('assets.warrantyEndsOn')} input={form.field('warrantyEndsOn')} onEntryErrorChange={wrong.watch('warrantyEndsOn')} />
          </SettingsGroup>
        </VStack>
      </form>
      {/* Outside the form, because Enter in the search for people must not save the asset. */}
      <SettingsGroup title={t('assets.people')} help={t('assets.peopleHelp')}>
        <DepartmentPicker
          value={department}
          onChange={(entry) => {
            setDepartment(entry);
            form.set('departmentId', entry?.id ?? '');
          }}
          status={form.field('departmentId').status}
        />
        {site && PEOPLE.map((task) => (
          <PersonField
            key={task}
            label={t(`assets.${task}`)}
            person={people[task]}
            onChange={(person) => setPerson(task, person)}
            site={site}
            canChoose={isAllowedIn(account, 'ViewMembers', site)}
            status={form.field(`${task}Id`).status}
          />
        ))}
        {site && !isAllowedIn(account, 'ViewMembers', site) && <Text color="secondary">{t('assets.peopleFixed')}</Text>}
      </SettingsGroup>
      <ProblemBanner error={form.error} endContent={reload} />
      <HStack><Button type="submit" form={formId} variant="primary" label={t('common.save')} isLoading={form.isPending} /></HStack>
    </VStack>
  );
}
