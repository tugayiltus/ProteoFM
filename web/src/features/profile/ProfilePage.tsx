import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict , accountKey } from '../../api/queries';
import type { components } from '../../api/schema';
import { LOCALES } from '../../i18n';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';

type Profile = components['schemas']['Profile'];

const profileKey = ['profile'] as const;

/** Stands for "as the organization has it", which the server stores as null. */
const DEFAULT = 'default';
const toChoice = (value: string | null) => value ?? DEFAULT;
const fromChoice = (value: string) => (value === DEFAULT ? null : value);

function ProfileForm({ profile, onSaved }: { profile: Profile; onSaved: () => void }) {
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
      await client.invalidateQueries({ queryKey: accountKey });
      onSaved();
      client.setQueryData(profileKey, saved);
    },
  });
  const reload = <Button label={t('common.reload')} onClick={() => void client.invalidateQueries({ queryKey: profileKey, exact: true })} />;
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
              { value: DEFAULT, label: t('field.languageDefault') },
              ...LOCALES.map((value) => ({ value, label: t(`language.${value}`) })),
            ]}
          />
          <Selector
            {...form.field('timeZone')}
            label={t('field.timeZone')}
            hasSearch
            options={[{ value: DEFAULT, label: t('field.timeZoneDefault') }, ...Intl.supportedValuesOf('timeZone')]}
          />
        </SettingsGroup>
        <HStack><Button label={t('common.save')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

export default function ProfilePage() {
  const { t } = useTranslation();
  const [savedVersion, setSavedVersion] = useState<number>();
  const { data: profile, error } = useQuery({ queryKey: profileKey, queryFn: () => unwrap(api.GET('/api/v1/profile')) });
  return (
    <Page title={t('profile.title')}>
      <ProblemBanner error={error} />
      {!profile && !error && <Spinner label={t('common.loading')} />}
      {savedVersion !== undefined && savedVersion !== profile?.version && <Done text={t('common.saved')} />}
      {profile && <ProfileForm key={profile.version} profile={profile} onSaved={() => setSavedVersion(profile.version)} />}
    </Page>
  );
}
