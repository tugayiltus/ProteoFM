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
import type { LocationItem } from '../locations/locations';
import { ScheduleFields } from '../maintenance/ScheduleFields';
import { numberInput, readSchedule, refused, REQUIRED_SCHEDULE, scheduleValues, useWrongEntries } from '../maintenance/schedule';
import { useFindTargets } from '../workOrders/useFindTargets';
import { CheckpointDialog } from './CheckpointDialog';
import { CheckpointList } from './CheckpointList';
import { checkpointsOf, draftsOf, faultsOf, type CheckpointDraft, type CheckpointFault } from './checkpoints';
import type { ProgramDetails, ProgramTerms } from './programs';

/** Two hours to begin a round, unless somebody says otherwise. */
const FIRST_WINDOW = '120';

interface Props {
  tree: LocationItem[];
  /** The program that is being changed. It keeps its site. */
  edited?: ProgramDetails;
  site?: string | null;
  onSave: (facilityId: string, terms: ProgramTerms) => Promise<unknown>;
  onReload?: () => void;
}

/** When the rounds of a program come, and what they visit. */
export function ProgramForm({ tree, edited, site: firstSite = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const terms = edited?.terms;
  const sites = tree.filter(({ id, kind, isActive, isSample }) => (
    kind === 'Facility' && isActive && !isSample && isAllowedIn(account, 'ManageWorkOrders', id)
  ));
  const startSite = edited?.item.facilityId ?? sites.find(({ id }) => id === firstSite)?.id ?? '';
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? account.organization.timeZone;
  const [team, setTeam] = useState<Entry | null>(terms?.teamId ? { id: terms.teamId, label: edited?.item.teamName ?? '–' } : null);
  const [opened, setOpened] = useState<{ id: string | null } | null>(null);
  const [addVisit, setAddVisit] = useState(0);
  // The server names a checkpoint by its position, so what it said counts only for the list that it saw.
  const [refusal, setRefusal] = useState<{ checkpoints: string; faults: CheckpointFault[] } | null>(null);
  const entries = useWrongEntries();
  const { watch } = entries;
  const form = useForm({
    initial: {
      facilityId: startSite,
      name: terms?.name ?? '',
      teamId: terms?.teamId ?? '',
      isActive: String(terms?.isActive ?? true),
      ...scheduleValues(terms, zoneOf(startSite)),
      windowMinutes: terms?.windowMinutes.toString() ?? FIRST_WINDOW,
      checkpoints: JSON.stringify(edited ? draftsOf(t, edited) : []),
    },
    required: ['facilityId', 'name', 'windowMinutes', ...REQUIRED_SCHEDULE],
    submit: async (values) => {
      const schedule = readSchedule(values, entries.names());
      const drafts = JSON.parse(values.checkpoints) as CheckpointDraft[];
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
        });
      } catch (error) {
        if (error instanceof ApiError) {
          setRefusal({ checkpoints: values.checkpoints, faults: faultsOf(error.fields) });
        }

        throw error;
      }
    },
  });
  const { facilityId: site, checkpoints: text } = form.values;
  const drafts = useMemo(() => JSON.parse(text) as CheckpointDraft[], [text]);
  const change = (next: CheckpointDraft[]) => form.set('checkpoints', JSON.stringify(next));
  const { findTeams } = useFindTargets(site);
  // Places, assets, teams and people belong to the site, and its clocks count.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('timeZone', zoneOf(value));
    form.set('teamId', '');
    setTeam(null);
    change([]);
  };
  const editedDraft = drafts.find(({ id }) => id === opened?.id) ?? null;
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
          <SettingsGroup title={t('inspectionPrograms.one')} help={t(edited ? 'inspectionPrograms.siteStays' : 'inspectionPrograms.siteHelp')}>
            {edited && <Text>{edited.item.facilityName}</Text>}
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
            <TextInput {...form.field('name')} label={t('inspectionPrograms.name')} />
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
              label={t('inspectionPrograms.isActive')}
              description={t('inspectionPrograms.isActiveHelp')}
              value={form.values.isActive === 'true'}
              onChange={(value) => form.set('isActive', String(value))}
            />
          </SettingsGroup>
          <CheckpointList
            drafts={drafts}
            faults={refusal?.checkpoints === text ? refusal.faults : []}
            status={form.field('checkpoints').status}
            canAdd={site !== ''}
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
              title: t('inspectionPrograms.dates'),
              help: t('inspectionPrograms.datesHelp'),
              startsOnHelp: t('inspectionPrograms.startsOnHelp'),
              endsOnHelp: t('workPage.endsOnHelp'),
              exceptionsHelp: t('inspectionPrograms.exceptionsHelp'),
            }}
          />
          <SettingsGroup title={t('inspectionPrograms.window')} help={t('inspectionPrograms.windowHelp')}>
            <NumberInput
              {...numberInput({ field: form.field, set: form.set, watch, name: 'windowMinutes' })}
              label={t('inspectionPrograms.window')}
              units={t('workOrders.minutes')}
            />
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('inspectionPrograms.save')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
      {/* Outside the form: what a dialog sends would reach a form around it too. */}
      {opened && (
        <CheckpointDialog
          tree={tree}
          site={site}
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
