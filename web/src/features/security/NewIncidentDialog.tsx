import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { SEVERITIES } from '../findings/findings';
import { placesIn, type LocationItem } from '../locations/locations';
import { SiteTimeInput } from '../reliability/SiteTimeInput';
import { useSiteTimes } from '../reliability/siteTimes';
import { useIncidentSteps } from './incidents';

const FIRST_SEVERITY = 'Medium';

interface Props {
  tree: LocationItem[];
  /** The site that the person looks at. */
  site: string | null;
  onRecorded: (id: string | null) => void;
  onClose: () => void;
}

/** Records what happened. Only people who handle incidents at the site can read it afterwards. */
export function NewIncidentDialog({ tree, site: firstSite, onRecorded, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const account = useSignedIn();
  const { create, refresh } = useIncidentSteps();
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'HandleIncidents', id));
  const only = sites.length === 1 ? sites[0]?.id : undefined;
  const zoneOf = (id: string) => tree.find((item) => item.id === id)?.timeZone ?? account.organization.timeZone;
  const form = useForm({
    initial: {
      facilityId: sites.find(({ id }) => id === firstSite)?.id ?? only ?? '',
      locationId: '', severity: FIRST_SEVERITY, title: '', description: '', occurredAt: '',
    },
    required: ['facilityId', 'severity', 'title', 'description'],
    submit: async (values) => {
      const incident = await create({
        facilityId: values.facilityId,
        locationId: values.locationId || null,
        severity: oneOf(SEVERITIES, values.severity) ?? FIRST_SEVERITY,
        title: values.title.trim(),
        description: values.description.trim(),
        occurredAt: times.read({ occurredAt: values.occurredAt }).occurredAt,
      });
      onRecorded(incident?.id ?? null);
    },
  });
  const { facilityId: site } = form.values;
  const zone = zoneOf(site);
  const times = useSiteTimes<'occurredAt'>(zone);
  return (
    <EditDialog
      title={t('incidents.record')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('facilityId')}
            label={t('members.site')}
            placeholder={t('common.choose')}
            options={sites.map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => {
              form.set('facilityId', value);
              form.set('locationId', '');
            }}
            hasSearch
          />
          {site && (
            <Selector
              {...form.field('locationId')}
              label={t('requests.place')}
              placeholder={t('incidents.wholeSite')}
              options={placesIn(t, tree, site, null)}
              onChange={(value) => form.set('locationId', value ?? '')}
              hasClear
              hasSearch
            />
          )}
          <Selector
            {...form.field('severity')}
            label={t('findings.severity')}
            description={t('incidents.severityHelp')}
            options={SEVERITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
          />
          <TextInput {...form.field('title')} label={t('incidents.what')} />
          <TextArea {...form.field('description')} label={t('requests.description')} description={t('incidents.descriptionHelp')} />
          <SiteTimeInput
            label={t('incidents.occurredAt')}
            description={t('incidents.occurredAtHelp', { zone })}
            input={form.field('occurredAt')}
            onEntry={(isWrong) => times.onEntry('occurredAt', isWrong)}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
