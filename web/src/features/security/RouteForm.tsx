import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { PlaceDialog } from '../cleaning/PlaceDialog';
import { PlaceList } from '../cleaning/PlaceList';
import { checkpointsOf, draftsOf, faultsOf, placesBelow, type PlaceDraft, type PlaceFault, type PlaceTexts } from '../cleaning/places';
import type { LocationItem } from '../locations/locations';
import { ScheduleFields } from '../maintenance/ScheduleFields';
import { numberInput, readSchedule, refused, REQUIRED_SCHEDULE, scheduleValues, useWrongEntries } from '../maintenance/schedule';
import { useFindTargets } from '../workOrders/useFindTargets';
import type { PatrolTerms, RouteDetails, RouteTerms } from './patrolRoutes';

/** One hour to walk to every point, unless somebody says otherwise. */
const FIRST_WINDOW = '60';
const TEXTS: PlaceTexts = { help: 'patrolRoutes.pointsHelp', first: 'inspectionPrograms.siteFirst', person: 'patrolRoutes.person' };

interface Props {
  tree: LocationItem[];
  /** The route that is being changed. It keeps its site. */
  edited?: RouteDetails;
  site?: string | null;
  onSave: (facilityId: string, terms: RouteTerms, patrol: PatrolTerms) => Promise<unknown>;
  onReload?: () => void;
}

/** When the patrols of a route come, and which points they visit. */
export function RouteForm({ tree, edited, site: firstSite = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const terms = edited?.program.terms;
  const sites = tree.filter(({ id, kind, isActive, isSample }) => (
    kind === 'Facility' && isActive && !isSample && isAllowedIn(account, 'ManageWorkOrders', id)
  ));
  const startSite = edited?.program.item.facilityId ?? sites.find(({ id }) => id === firstSite)?.id ?? '';
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? account.organization.timeZone;
  const [team, setTeam] = useState<Entry | null>(terms?.teamId ? { id: terms.teamId, label: edited?.program.item.teamName ?? '–' } : null);
  const [opened, setOpened] = useState<{ id: string | null } | null>(null);
  const [addVisit, setAddVisit] = useState(0);
  // The server names a point by its position, so what it said counts only for the list that it saw.
  const [refusal, setRefusal] = useState<{ points: string; faults: PlaceFault[] } | null>(null);
  const entries = useWrongEntries();
  const { watch } = entries;
  const form = useForm({
    initial: {
      facilityId: startSite,
      name: terms?.name ?? '',
      teamId: terms?.teamId ?? '',
      shift: edited?.patrol.shift ?? '',
      isActive: String(terms?.isActive ?? true),
      ...scheduleValues(terms, zoneOf(startSite)),
      windowMinutes: terms?.windowMinutes.toString() ?? FIRST_WINDOW,
      checkpoints: JSON.stringify(edited ? draftsOf(edited.program) : []),
    },
    required: ['facilityId', 'shift', 'name', 'windowMinutes', ...REQUIRED_SCHEDULE],
    submit: async (values) => {
      const schedule = readSchedule(values, entries.names());
      const points = JSON.parse(values.checkpoints) as PlaceDraft[];
      if (points.length === 0) {
        throw refused({ checkpoints: ['inspection_program.checkpoints_range'] });
      }

      try {
        await onSave(values.facilityId, {
          ...schedule,
          name: values.name.trim(),
          teamId: values.teamId || null,
          windowMinutes: Number(values.windowMinutes),
          isActive: values.isActive === 'true',
          checkpoints: checkpointsOf(points),
        }, { shift: values.shift.trim() });
      } catch (error) {
        if (error instanceof ApiError) {
          setRefusal({ points: values.checkpoints, faults: faultsOf(error.fields) });
        }

        throw error;
      }
    },
  });
  const { facilityId: site, checkpoints: text } = form.values;
  const points = useMemo(() => JSON.parse(text) as PlaceDraft[], [text]);
  const change = (next: PlaceDraft[]) => form.set('checkpoints', JSON.stringify(next));
  const { findTeams } = useFindTargets(site);
  // Points, teams and people belong to the site, and its clocks count.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('timeZone', zoneOf(value));
    form.set('teamId', '');
    setTeam(null);
    change([]);
  };
  const editedPoint = points.find(({ id }) => id === opened?.id) ?? null;
  return (
    <>
      {!opened && <UnsavedChanges isUnsaved={form.isUnsaved} />}
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('patrolRoutes.one')} help={t(edited ? 'patrolRoutes.siteStays' : 'patrolRoutes.siteHelp')}>
            {edited && <Text>{edited.program.item.facilityName}</Text>}
            {!edited && (
              <Selector
                {...form.field('facilityId')}
                label={t('members.site')}
                placeholder={t('common.choose')}
                options={sites.map(({ id, name }) => ({ value: id, label: name }))}
                onChange={changeSite}
                hasSearch
              />
            )}
            <TextInput {...form.field('name')} label={t('cleaningPrograms.name')} />
            <TextInput {...form.field('shift')} label={t('cleaningPrograms.shift')} description={t('patrolRoutes.shiftHelp')} />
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
              label={t('patrolRoutes.isActive')}
              description={t('patrolRoutes.isActiveHelp')}
              value={form.values.isActive === 'true'}
              onChange={(value) => form.set('isActive', String(value))}
            />
          </SettingsGroup>
          <PlaceList
            texts={TEXTS}
            drafts={points}
            faults={refusal?.points === text ? refusal.faults : []}
            status={form.field('checkpoints').status}
            canAdd={site !== ''}
            addVisit={addVisit}
            onChange={change}
            onRemove={(id) => {
              change(points.filter((one) => one.id !== id));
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
              help: t('patrolRoutes.datesHelp'),
              startsOnHelp: t('patrolRoutes.startsOnHelp'),
              endsOnHelp: t('workPage.endsOnHelp'),
              exceptionsHelp: t('patrolRoutes.exceptionsHelp'),
            }}
          />
          <SettingsGroup title={t('patrolRoutes.window')} help={t('patrolRoutes.windowHelp')}>
            <NumberInput
              {...numberInput({ field: form.field, set: form.set, watch, name: 'windowMinutes' })}
              label={t('patrolRoutes.window')}
              units={t('workOrders.minutes')}
            />
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('patrolRoutes.save')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
      {/* Outside the form: what a dialog sends would reach a form around it too. */}
      {opened && (
        <PlaceDialog
          texts={TEXTS}
          site={site}
          // A route may pass the same place twice, so no place is taken away.
          places={placesBelow(tree, site, editedPoint?.place.id ?? null)}
          edited={editedPoint}
          isPageUnsaved={form.isUnsaved}
          onSave={(next) => {
            change(editedPoint
              ? points.map((one) => (one.id === editedPoint.id ? { ...next, id: one.id } : one))
              : [...points, { ...next, id: crypto.randomUUID() }]);
            setOpened(null);
          }}
          onClose={() => setOpened(null)}
        />
      )}
    </>
  );
}
