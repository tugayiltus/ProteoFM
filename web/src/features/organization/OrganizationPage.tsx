import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { accountKey, isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { LOCALES } from '../../i18n';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { OrganizationLogo } from '../../shell/OrganizationLogo';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ReloadButton } from '../../shell/ReloadButton';
import { SaveButton } from '../../shell/SaveButton';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { timeZonesWith } from '../../shell/timeZones';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useNumberEntries } from '../fieldRules/useNumberEntries';
import { Upload } from '../files/Upload';
import { fileBody, IMAGE_TYPES, MAX_FILE_SIZE, pauseWhileChecked, useFileSize } from '../files/files';
import { ReopenTour } from '../onboarding/SetupTour';
import { operationRoot } from '../operationViews/operationViews';

type Settings = components['schemas']['OrganizationSettings'];
type Step = components['schemas']['SetupStep'];

const LOGO_SIZE = 96;

/** Where a step is done. The logo is on this page. */
const STEP_PAGES: Record<Exclude<Step, 'Logo'>, string> = {
  Locations: '/locations', Members: '/admin/invitations', Categories: '/admin/categories', Assets: '/assets',
};

/** The longest text that the server takes. */
const MAX_NOTE = 2000;
/** The longest time that the server takes for a repeated fault, in days. */
const MAX_REPEAT_DAYS = 365;
const settingsKey = (orgId: string) => ['orgs', orgId, 'settings'] as const;
const stepsKey = (orgId: string) => ['orgs', orgId, 'setup-steps'] as const;

const useOrgId = () => useSignedIn().organization.id;

/** Reads the settings again, and the name and the logo in the frame of the app with them. */
function useRefresh() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => Promise.all([
    client.invalidateQueries({ queryKey: settingsKey(orgId) }),
    client.invalidateQueries({ queryKey: stepsKey(orgId) }),
    client.invalidateQueries({ queryKey: accountKey }),
    // The days of a repeated fault change what the operation views count.
    client.invalidateQueries({ queryKey: operationRoot(orgId) }),
  ]);
}

function SettingsForm({ settings, isSaved, onSaved }: { settings: Settings; isSaved: boolean; onSaved: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const { watch, requireReadable } = useNumberEntries();
  const form = useForm({
    initial: {
      name: settings.name, defaultLocale: settings.defaultLocale, timeZone: settings.timeZone, personalDataNote: settings.personalDataNote ?? '',
      repeatDays: String(settings.repeatDays),
    },
    required: ['name', 'repeatDays'],
    submit: async (values) => {
      requireReadable();
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/settings', {
        params: { path: { orgId } }, body: {
          ...values, name: values.name.trim(), personalDataNote: values.personalDataNote.trim(), repeatDays: Number(values.repeatDays), version: settings.version,
        },
      }));
      onSaved();
      await refresh();
    },
  });
  const { status: repeatStatus } = form.field('repeatDays');
  const reload = <ReloadButton isUnsaved={form.isUnsaved} onReload={() => void refresh()} />;
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner error={form.error} endContent={isConflict(form.error) ? reload : undefined} />
        <SettingsGroup title={t('organization.general')} help={t('organization.generalHelp')}>
          <TextInput {...form.field('name')} label={t('organization.name')} />
          <TextInput
            label={t('organization.slug')} value={settings.slug} description={t('organization.slugHelp')} onChange={() => undefined} isReadOnly
          />
        </SettingsGroup>
        <SettingsGroup title={t('organization.regional')} help={t('organization.regionalHelp')}>
          <Selector
            {...form.field('defaultLocale')}
            label={t('language.label')}
            options={LOCALES.map((value) => ({ value, label: t(`language.${value}`) }))}
          />
          <Selector
            {...form.field('timeZone')}
            label={t('field.timeZone')}
            hasSearch
            options={timeZonesWith(settings.timeZone)}
          />
        </SettingsGroup>
        <SettingsGroup title={t('organization.reports')} help={t('organization.reportsHelp')}>
          <NumberInput
            label={t('organization.repeatDays')}
            description={t('organization.repeatDaysHelp')}
            value={Number(form.values.repeatDays)}
            onChange={(value) => form.set('repeatDays', String(value))}
            onEntryErrorChange={watch('repeatDays')}
            min={1}
            max={MAX_REPEAT_DAYS}
            isIntegerOnly
            isRequired
            {...(repeatStatus && { status: repeatStatus })}
          />
        </SettingsGroup>
        <SettingsGroup title={t('organization.dataNote')} help={t('organization.dataNoteHelp')}>
          <TextArea {...form.field('personalDataNote')} label={t('organization.dataNoteLabel')} maxLength={MAX_NOTE} />
        </SettingsGroup>
        <SaveButton isPending={form.isPending} isSaved={isSaved && !form.isPending && !form.isUnsaved} />
      </VStack>
    </form>
  );
}

function Logo({ settings: { logoId, logoState }, headingRef }: { settings: Settings; headingRef: Ref<HTMLHeadingElement> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const client = useQueryClient();
  const writeSize = useFileSize();
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/settings/logo', {
    params: { path: { orgId }, query: { name: file.name } }, ...fileBody(file),
  })).finally(refresh);
  const remove = (id: string) => unwrap(api.DELETE('/api/v1/orgs/{orgId}/files/{id}', { params: { path: { orgId, id } } })).finally(refresh);
  // The frame reads the logo with the account, and the end of the check is only seen here.
  useEffect(() => {
    void client.invalidateQueries({ queryKey: accountKey });
  }, [client, logoId]);
  return (
    <SettingsGroup title={t('organization.logo')} help={t('organization.logoWhere')} headingRef={headingRef}>
      {logoId && <OrganizationLogo organizationId={orgId} logoId={logoId} size={LOGO_SIZE} alt={t('organization.currentLogo')} />}
      {logoState && logoState !== 'Clean' && <Text color="secondary">{t(`files.state.${logoState}`)}</Text>}
      <Upload
        label={t('organization.logo')} help={t('organization.logoHelp', { size: writeSize(MAX_FILE_SIZE) })} accept={IMAGE_TYPES} send={send}
      />
      {logoId && (
        <HStack>
          <ConfirmButton label={t('organization.removeLogo')} question={t('organization.removeQuestion')} onConfirm={() => remove(logoId)} />
        </HStack>
      )}
    </SettingsGroup>
  );
}

function SetupSteps({ onLogo }: { onLogo: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data, error } = useQuery({
    queryKey: stepsKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/setup-steps', { params: { path: { orgId } } })),
  });
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('organization.steps')}</Heading>
      <Text type="supporting" color="secondary">{t('organization.stepsHelp')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <List aria-label={t('organization.steps')} hasDividers>
          {data.map(({ step, isDone }) => (
            <ListItem
              key={step}
              label={t(`organization.${step}`)}
              {...(step === 'Logo' ? { onClick: onLogo } : { href: STEP_PAGES[step] })}
              endContent={<Badge variant={isDone ? 'success' : 'neutral'} label={t(isDone ? 'organization.done' : 'organization.open')} />}
            />
          ))}
        </List>
      )}
      <ReopenTour />
    </VStack>
  );
}

/** The name, logo, language and time zone of the organization, and what is left to set up. */
export default function OrganizationPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const logo = useRef<HTMLHeadingElement>(null);
  const [savedVersion, setSavedVersion] = useState<number>();
  const { data: settings, error } = useQuery({
    queryKey: settingsKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/settings', { params: { path: { orgId } } })),
    refetchInterval: ({ state }) => pauseWhileChecked([state.data?.logoState ?? null]),
  });
  return (
    <Page title={t('organization.title')}>
      <ProblemBanner error={error} />
      {!settings && !error && <Spinner label={t('common.loading')} />}
      {settings && (
        <>
          <SetupSteps onLogo={() => logo.current?.focus()} />
          <SettingsForm
            key={settings.version}
            settings={settings}
            isSaved={savedVersion !== undefined && savedVersion !== settings.version}
            onSaved={() => setSavedVersion(settings.version)}
          />
          <Logo settings={settings} headingRef={logo} />
        </>
      )}
    </Page>
  );
}
