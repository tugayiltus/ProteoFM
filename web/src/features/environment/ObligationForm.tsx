import { Button } from '@astryxdesign/core/Button';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { RecordPicker } from '../assets/RecordPicker';
import { oneOf, type Entry } from '../assets/assets';
import type { LocationItem } from '../locations/locations';
import { numberInput, useWrongEntries } from '../maintenance/schedule';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { useVersion, type ProcedureEntry } from '../procedures/procedures';
import { RECURRENCE_UNITS } from '../workOrders/repetition';
import { useFindTargets } from '../workOrders/useFindTargets';
import { MEDIA, refuseWrong, type NewObligation, type ObligationItem } from './environment';

/** A week to enter the record after a period, unless somebody says otherwise. */
const FIRST_GRACE = '7';

interface Props {
  tree: LocationItem[];
  /** The obligation that is being changed. It keeps its site, its form and its periods. */
  edited?: ObligationItem;
  onSave: (values: NewObligation) => Promise<unknown>;
  onReload?: () => Promise<unknown>;
}

/** What has to be recorded, who is responsible, and how often. */
export function ObligationForm({ tree, edited, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const sites = tree.filter(({ id, kind, isActive, isSample }) => (
    kind === 'Facility' && isActive && !isSample && isAllowedIn(account, 'ManageWorkOrders', id)
  ));
  const [person, setPerson] = useState<Entry | null>(edited?.responsible ? { id: edited.responsible.id, label: edited.responsible.name } : null);
  const [team, setTeam] = useState<Entry | null>(edited?.team ? { id: edited.team.id, label: edited.team.name } : null);
  const [procedure, setProcedure] = useState<ProcedureEntry | null>(null);
  const version = useVersion(procedure?.id ?? '', procedure?.number ?? null);
  const numbers = (version.data?.definition.sections ?? []).flatMap(({ fields }) => fields)
    .flatMap((field) => (field.type === 'number' && field.unit ? [{ value: field.id, label: `${field.label} (${field.unit})` }] : []));
  const wrong = useWrongEntries();
  const form = useForm({
    initial: {
      facilityId: edited?.facilityId ?? '', medium: edited?.medium ?? '', name: edited?.name ?? '', source: edited?.source ?? '',
      responsibleId: edited?.responsible?.id ?? '', teamId: edited?.team?.id ?? '', procedureId: edited?.procedureId ?? '', fieldId: edited?.fieldId ?? '',
      periodUnit: edited?.periodUnit ?? 'Month', periodEvery: edited?.periodEvery.toString() ?? '1', startsOn: edited?.startsOn ?? '',
      graceDays: edited?.graceDays.toString() ?? FIRST_GRACE, endsOn: edited?.endsOn ?? '',
    },
    required: ['facilityId', 'medium', 'name', 'source', 'procedureId', 'fieldId', 'periodUnit', 'periodEvery', 'startsOn', 'graceDays'],
    submit: async (values) => {
      refuseWrong(wrong);
      await onSave({
        facilityId: values.facilityId,
        medium: oneOf(MEDIA, values.medium) ?? 'Waste',
        name: values.name.trim(),
        source: values.source.trim(),
        responsibleId: values.responsibleId || null,
        teamId: values.teamId || null,
        procedureId: values.procedureId,
        fieldId: values.fieldId,
        periodUnit: oneOf(RECURRENCE_UNITS, values.periodUnit) ?? 'Month',
        periodEvery: Number(values.periodEvery),
        startsOn: values.startsOn,
        graceDays: Number(values.graceDays),
        endsOn: values.endsOn || null,
      });
    },
  });
  const { field, set } = form;
  const site = form.values.facilityId;
  const { findPeople, findTeams } = useFindTargets(site);
  // People and teams belong to the site.
  const changeSite = (value: string) => {
    set('facilityId', value);
    set('responsibleId', '');
    set('teamId', '');
    setPerson(null);
    setTeam(null);
  };
  const number = (name: 'periodEvery' | 'graceDays') => numberInput({ field, set, watch: wrong.watch, name });
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('environment.one')} {...(edited && { help: t('environment.changeHelp') })}>
            {edited && <Text>{edited.facilityName}</Text>}
            {!edited && (
              <>
                <Selector
                  {...field('facilityId')}
                  label={t('members.site')}
                  placeholder={t('common.choose')}
                  options={sites.map(({ id, name }) => ({ value: id, label: name }))}
                  onChange={changeSite}
                  hasSearch
                />
                <Selector
                  {...field('medium')}
                  label={t('environment.medium')}
                  placeholder={t('common.choose')}
                  options={MEDIA.map((value) => ({ value, label: t(`environment.mediums.${value}`) }))}
                />
              </>
            )}
            <TextInput {...field('name')} label={t('environment.name')} />
            <TextInput {...field('source')} label={t('environment.source')} description={t('environment.sourceHelp')} />
          </SettingsGroup>
          {site && (
            <SettingsGroup title={t('environment.owner')} help={t('environment.ownerHelp')}>
              <RecordPicker
                label={t('approvals.person')}
                placeholder={t('workOrders.findTechnician')}
                none={t('people.none')}
                find={findPeople}
                value={person}
                onChange={(next) => {
                  setPerson(next);
                  set('responsibleId', next?.id ?? '');
                }}
                status={field('responsibleId').status}
              />
              <RecordPicker
                label={t('approvals.team')}
                placeholder={t('approvals.findTeam')}
                none={t('teams.none')}
                find={findTeams}
                value={team}
                onChange={(next) => {
                  setTeam(next);
                  set('teamId', next?.id ?? '');
                }}
                status={field('teamId').status}
              />
            </SettingsGroup>
          )}
          {!edited && (
            <SettingsGroup title={t('environment.facts')} help={t('environment.formHelp')}>
              <ProcedurePicker<ProcedureEntry>
                label={t('environment.form')}
                value={procedure}
                onChange={(next) => {
                  setProcedure(next);
                  set('procedureId', next?.id ?? '');
                  set('fieldId', '');
                }}
                status={field('procedureId').status}
                isRequired
              />
              <ProblemBanner error={version.error} />
              {version.data && numbers.length === 0 && <Text>{t('environment.noFields')}</Text>}
              {numbers.length > 0 && (
                <Selector {...field('fieldId')} label={t('environment.field')} placeholder={t('common.choose')} options={numbers} />
              )}
            </SettingsGroup>
          )}
          <SettingsGroup title={t('environment.period')} help={t('environment.periodHelp')}>
            {!edited && (
              <>
                <NumberInput {...number('periodEvery')} label={t('workPage.every')} />
                <Selector
                  {...field('periodUnit')}
                  label={t('workPage.unit')}
                  options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
                />
                <DayInput label={t('environment.startsOn')} input={field('startsOn')} onEntryErrorChange={wrong.watch('startsOn')} />
                <NumberInput {...number('graceDays')} label={t('environment.graceDays')} />
              </>
            )}
            <DayInput label={t('environment.endsOn')} input={field('endsOn')} onEntryErrorChange={wrong.watch('endsOn')} />
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('environment.save')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}
