import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { accountKey, isConflict, profileKey } from '../../api/queries';
import type { components } from '../../api/schema';
import { LOCALES, openChoice } from '../../i18n';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ReloadButton } from '../../shell/ReloadButton';
import { SaveButton } from '../../shell/SaveButton';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { timeZonesWith } from '../../shell/timeZones';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PhoneGroup } from './PhoneGroup';
import { ViewGroup } from './ViewGroup';

type Profile = components['schemas']['Profile'];

/** Stands for "as browser and organization have it", which the server stores as null. */
const DEFAULT = 'default';
const toChoice = (value: string | null) => value ?? DEFAULT;
const fromChoice = (value: string) => (value === DEFAULT ? null : value);

interface FormProps { profile: Profile; isSaved: boolean; onSaved: (saved: Profile) => void; onReload: () => void }

function ProfileForm({ profile, isSaved, onSaved, onReload }: FormProps) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const form = useForm({
    initial: { displayName: profile.displayName, locale: toChoice(profile.locale), timeZone: toChoice(profile.timeZone) },
    required: ['displayName'],
    submit: async (values) => {
      const saved = await unwrap(api.PUT('/api/v1/profile', {
        body: {
          displayName: values.displayName.trim(),
          locale: fromChoice(values.locale),
          timeZone: fromChoice(values.timeZone),
          version: profile.version,
        },
      }));
      openChoice.forget();
      await client.invalidateQueries({ queryKey: accountKey });
      client.setQueryData(profileKey, saved);
      onSaved(saved);
    },
  });
  const locale = toChoice(profile.locale);
  const [followed, setFollowed] = useState(locale);
  if (followed !== locale) {
    // The language was changed beside this page. The field follows, and what is typed in the others stays.
    setFollowed(locale);
    form.set('locale', locale);
  }

  const reload = <ReloadButton isUnsaved={form.isUnsaved} onReload={onReload} />;
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner error={form.error} endContent={isConflict(form.error) ? reload : undefined} />
        <SettingsGroup title={t('profile.personal')} help={t('profile.personalHelp')}>
          <TextInput {...form.field('displayName')} label={t('field.displayName')} autoComplete="name" />
          <TextInput label={t('field.email')} value={profile.email ?? ''} description={t('profile.emailHelp')} isReadOnly />
        </SettingsGroup>
        <SettingsGroup title={t('profile.regional')} help={t('profile.regionalHelp')}>
          <Selector
            {...form.field('locale')}
            label={t('language.label')}
            options={[
              { value: DEFAULT, label: t('field.languageAutomatic') },
              ...LOCALES.map((value) => ({ value, label: t(`language.${value}`) })),
            ]}
          />
          <Selector
            {...form.field('timeZone')}
            label={t('field.timeZone')}
            hasSearch
            options={[{ value: DEFAULT, label: t('field.timeZoneDefault') }, ...timeZonesWith(profile.timeZone)]}
          />
        </SettingsGroup>
        <SaveButton isPending={form.isPending} isSaved={isSaved && !form.isPending && !form.isUnsaved} />
      </VStack>
    </form>
  );
}

export default function ProfilePage() {
  const { t } = useTranslation();
  const { vendorId } = useSignedIn();
  const [saved, setSaved] = useState<Profile>();
  const [reloads, setReloads] = useState(0);
  const { data, error, refetch } = useQuery({ queryKey: profileKey, queryFn: () => unwrap(api.GET('/api/v1/profile')) });
  const profile = saved && data && saved.version > data.version ? saved : data;
  // A form starts again with new values, but not when only the language is new.
  const start = profile && JSON.stringify([profile.displayName, profile.email, profile.timeZone, saved?.version, reloads]);
  return (
    <Page title={t('profile.title')}>
      <ProblemBanner error={error} />
      {!profile && !error && <Spinner label={t('common.loading')} />}
      {profile && (
        <ProfileForm
          key={start}
          profile={profile}
          isSaved={saved !== undefined}
          onSaved={setSaved}
          onReload={() => void refetch().then(() => setReloads((count) => count + 1))}
        />
      )}
      {profile && vendorId === null && <ViewGroup />}
      {profile && <PhoneGroup />}
    </Page>
  );
}
