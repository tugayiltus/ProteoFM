import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { useWrongEntries } from '../maintenance/schedule';
import { refuseWrong, useEvidence } from './environment';

/** Makes the evidence of one site for a range of days. A page that is about one site names it, any other page gives the sites to choose from. */
export function EvidenceExport({ site, sites }: { site?: string; sites?: LocationItem[] }) {
  const { t } = useTranslation();
  const download = useEvidence();
  const wrong = useWrongEntries();
  // What was said about a file belongs to the site and the days that it was made for.
  const [saved, setSaved] = useState<{ name: string; question: string } | null>(null);
  const questionOf = ({ facilityId, from, to }: { facilityId: string; from: string; to: string }) => [facilityId, from, to].join(' ');
  const form = useForm({
    initial: { facilityId: site ?? '', from: '', to: '' },
    required: ['facilityId', 'from', 'to'],
    submit: async (values) => {
      setSaved(null);
      refuseWrong(wrong);
      setSaved({ name: await download(values), question: questionOf(values) });
    },
  });
  return (
    <SettingsGroup title={t('environment.evidence')} help={t('environment.evidenceHelp')}>
      <ProblemBanner error={form.error} />
      {saved?.question === questionOf(form.values) && <Done text={t('reports.saved', { name: saved.name })} />}
      <form {...form.formProps}>
        <VStack gap={4}>
          {site === undefined && (
            <Selector
              {...form.field('facilityId')}
              label={t('members.site')}
              placeholder={t('common.choose')}
              options={(sites ?? []).map(({ id, name }) => ({ value: id, label: name }))}
              hasSearch
            />
          )}
          <DayInput label={t('environment.from')} input={form.field('from')} onEntryErrorChange={wrong.watch('from')} />
          <DayInput label={t('environment.to')} input={form.field('to')} onEntryErrorChange={wrong.watch('to')} />
          <HStack><Button type="submit" label={t('environment.download')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </SettingsGroup>
  );
}

/** The same for every site where the person manages the work. */
export function EvidenceOfSites() {
  const account = useSignedIn();
  const { data, error } = useLocationTree();
  const sites = data?.filter(({ id, kind, isSample }) => kind === 'Facility' && !isSample && isAllowedIn(account, 'ManageWorkOrders', id));
  return (
    <>
      <ProblemBanner error={error} />
      {sites && <EvidenceExport sites={sites} />}
    </>
  );
}
