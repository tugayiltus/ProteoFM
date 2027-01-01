import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { SiteSelector } from '../inspections/SiteSelector';
import type { LocationItem } from '../locations/locations';
import { ScheduleFields } from '../maintenance/ScheduleFields';
import { numberInput, readSchedule, refused, REQUIRED_SCHEDULE, scheduleValues, useWrongEntries } from '../maintenance/schedule';
import { useFindTargets } from '../workOrders/useFindTargets';
import { PlaceDialog } from './PlaceDialog';
import { PlaceList } from './PlaceList';
import { checkpointsOf, draftsOf, faultsOf, linesOf, placesBelow, type PlaceDraft, type PlaceFault, type PlaceTexts } from './places';
import type { CleaningTerms, ProgramDetails, ProgramTerms } from './programs';

/** Two hours to begin a round, unless somebody says otherwise. */
const FIRST_WINDOW = '120';
const TEXTS: PlaceTexts = { help: 'cleaningPrograms.placesHelp', first: 'cleaningPrograms.zoneFirst', person: 'cleaningPrograms.person' };

interface Props {
  tree: LocationItem[];
  /** The program that is being changed. It keeps its site. */
  edited?: ProgramDetails;
  site?: string | null;
  onSave: (facilityId: string, terms: ProgramTerms, cleaning: CleaningTerms) => Promise<unknown>;
  onReload?: () => Promise<unknown>;
}

/** When the rounds of a program come, and what they visit. */
export function ProgramForm({ tree, edited, site: firstSite = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const terms = edited?.program.terms;
  const cleaning = edited?.cleaning;
  const sites = tree.filter(({ id, kind, isActive, isSample }) => (
    kind === 'Facility' && isActive && !isSample && isAllowedIn(account, 'ManageWorkOrders', id)
  ));
  const startSite = edited?.program.item.facilityId ?? sites.find(({ id }) => id === firstSite)?.id ?? '';
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? account.organization.timeZone;
  const [team, setTeam] = useState<Entry | null>(terms?.teamId ? { id: terms.teamId, label: edited?.program.item.teamName ?? '–' } : null);
  const [opened, setOpened] = useState<{ id: string | null } | null>(null);
  const [addVisit, setAddVisit] = useState(0);
  // The server names a place by its position, so what it said counts only for the list that it saw.
  const [refusal, setRefusal] = useState<{ checkpoints: string; faults: PlaceFault[] } | null>(null);
  const entries = useWrongEntries();
  const { watch } = entries;
  const form = useForm({
    initial: {
      facilityId: startSite,
      name: terms?.name ?? '',
      teamId: terms?.teamId ?? '',
      zoneId: cleaning?.zoneId ?? '',
      shift: cleaning?.shift ?? '',
      products: cleaning?.products.join('\n') ?? '',
      equipment: cleaning?.equipment.join('\n') ?? '',
      isActive: String(terms?.isActive ?? true),
      ...scheduleValues(terms, zoneOf(startSite)),
      windowMinutes: terms?.windowMinutes.toString() ?? FIRST_WINDOW,
      checkpoints: JSON.stringify(edited ? draftsOf(edited.program) : []),
    },
    required: ['facilityId', 'zoneId', 'shift', 'name', 'windowMinutes', ...REQUIRED_SCHEDULE],
    submit: async (values) => {
      const schedule = readSchedule(values, entries.names());
      const drafts = JSON.parse(values.checkpoints) as PlaceDraft[];
      if (drafts.length === 0) {
        throw refused({ checkpoints: ['inspection_program.checkpoints_range'] });
      }

      try {
        await onSave(values.facilityId, {
          ...schedule,
          name: values.name.trim(),
          teamId: values.teamId || null,
          windowMinutes: Number(values.windowMinutes),
          isActive: values.isActive === 'true',
          checkpoints: checkpointsOf(drafts),
        }, {
          zoneId: values.zoneId, shift: values.shift.trim(), products: linesOf(values.products), equipment: linesOf(values.equipment),
        });
      } catch (error) {
        if (error instanceof ApiError) {
          setRefusal({ checkpoints: values.checkpoints, faults: faultsOf(error.fields) });
        }

        throw error;
      }
    },
  });
  const { facilityId: site, zoneId: zone, checkpoints: text } = form.values;
  const drafts = useMemo(() => JSON.parse(text) as PlaceDraft[], [text]);
  const change = (next: PlaceDraft[]) => form.set('checkpoints', JSON.stringify(next));
  const { findTeams } = useFindTargets(site);
  // Zones, places, teams and people belong to the site, and its clocks count.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('timeZone', zoneOf(value));
    form.set('teamId', '');
    form.set('zoneId', '');
    setTeam(null);
    change([]);
  };
  // The places stay when the zone changes, so the form says which of them the server would refuse.
  const outside = new Set(zone ? drafts.filter(({ place }) => (
    placesBelow(tree, zone, place.id).every(({ value }) => value !== place.id)
  )).map(({ id }) => id) : []);
  const editedDraft = drafts.find(({ id }) => id === opened?.id) ?? null;
  // A round visits a place once.
  const freePlaces = placesBelow(tree, zone, editedDraft?.place.id ?? null).filter(({ value }) => (
    value === editedDraft?.place.id || drafts.every(({ place }) => place.id !== value)
  ));
  return (
    <>
      {!opened && <UnsavedChanges isUnsaved={form.isUnsaved} />}
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('cleaningPrograms.one')} help={t(edited ? 'cleaningPrograms.siteStays' : 'cleaningPrograms.siteHelp')}>
            {edited && <Text>{edited.program.item.facilityName}</Text>}
            {!edited && (
              <SiteSelector input={form.field('facilityId')} sites={sites} hasEntries={drafts.length > 0 || team !== null || zone !== ''} onChange={changeSite} />
            )}
            <TextInput {...form.field('name')} label={t('cleaningPrograms.name')} />
            {site && (
              <Selector
                {...form.field('zoneId')}
                label={t('cleaningPrograms.zone')}
                description={t('cleaningPrograms.zoneHelp')}
                placeholder={t('common.choose')}
                options={placesBelow(tree, site, cleaning?.zoneId ?? null)}
                hasSearch
              />
            )}
            {outside.size > 0 && (
              <FieldStatus type="warning" variant="detached" message={t('cleaningPrograms.outsideCount', { count: outside.size })} />
            )}
            <TextInput {...form.field('shift')} label={t('cleaningPrograms.shift')} description={t('cleaningPrograms.shiftHelp')} />
            {site && (
              <RecordPicker
                label={t('approvals.team')}
                placeholder={t('approvals.findTeam')}
                none={t('teams.none')}
                find={findTeams}
                value={team}
                onChange={(next) => {
                  setTeam(next);
                  form.set('teamId', next?.id ?? '');
                }}
                status={form.field('teamId').status}
              />
            )}
            <CheckboxInput
              label={t('cleaningPrograms.isActive')}
              description={t('cleaningPrograms.isActiveHelp')}
              value={form.values.isActive === 'true'}
              onChange={(value) => form.set('isActive', String(value))}
            />
          </SettingsGroup>
          <SettingsGroup title={t('cleaningPrograms.supplies')} help={t('cleaningPrograms.suppliesHelp')}>
            <TextArea {...form.field('products')} label={t('cleaningPrograms.products')} />
            <TextArea {...form.field('equipment')} label={t('cleaningPrograms.equipment')} />
          </SettingsGroup>
          <PlaceList
            texts={TEXTS}
            drafts={drafts}
            faults={refusal?.checkpoints === text ? refusal.faults : []}
            outside={outside}
            status={form.field('checkpoints').status}
            canAdd={zone !== ''}
            addVisit={addVisit}
            onChange={change}
            onRemove={(id) => {
              change(drafts.filter((one) => one.id !== id));
              setAddVisit((count) => count + 1);
            }}
            onOpen={(id) => setOpened({ id })}
          />
          <ScheduleFields
            field={form.field}
            set={form.set}
            watch={watch}
            texts={{
              title: t('cleaningPrograms.dates'),
              help: t('cleaningPrograms.datesHelp'),
              startsOnHelp: t('cleaningPrograms.startsOnHelp'),
              endsOnHelp: t('workPage.endsOnHelp'),
              exceptionsHelp: t('cleaningPrograms.exceptionsHelp'),
            }}
          />
          <SettingsGroup title={t('cleaningPrograms.window')} help={t('cleaningPrograms.windowHelp')}>
            <NumberInput
              {...numberInput({ field: form.field, set: form.set, watch, name: 'windowMinutes' })}
              label={t('cleaningPrograms.window')}
              units={t('workOrders.minutes')}
            />
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('cleaningPrograms.save')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
      {/* Outside the form: what a dialog sends would reach a form around it too. */}
      {opened && (
        <PlaceDialog
          texts={TEXTS}
          site={site}
          places={freePlaces}
          edited={editedDraft}
          isPageUnsaved={form.isUnsaved}
          onSave={(next) => {
            change(editedDraft
              ? drafts.map((one) => (one.id === editedDraft.id ? { ...next, id: one.id } : one))
              : [...drafts, { ...next, id: crypto.randomUUID() }]);
            setOpened(null);
          }}
          onClose={() => setOpened(null)}
        />
      )}
    </>
  );
}
