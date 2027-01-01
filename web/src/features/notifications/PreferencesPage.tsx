import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Switch } from '@astryxdesign/core/Switch';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useSignedIn } from '../../shell/useSignedIn';
import { canUseMessages } from '../messages/messages';
import { MessageSettings } from './MessageSettings';
import { usePreferences, useSavePreferences, type NotificationPreferences } from './notifications';

/** What the signed-in person wants to be told. Each switch is saved at once. */
export default function PreferencesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = usePreferences();
  const save = useSavePreferences();
  // While a change is on its way the page shows it. A refused one goes back.
  const shown = save.isPending ? save.variables : data;
  const choice = (name: keyof NotificationPreferences) => shown && (
    <Switch
      label={t(`preferences.${name}`)}
      description={t(`preferences.${name}Help`)}
      value={shown[name]}
      onChange={(value) => save.mutate({ ...shown, [name]: value })}
      isDisabled={save.isPending}
    />
  );
  return (
    <Page title={t('preferences.title')}>
      <ProblemBanner error={error ?? save.error} />
      {save.isSuccess && <Done text={t('common.saved')} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <SettingsGroup title={t('preferences.events')} help={t('preferences.eventsHelp')}>
            {choice('comments')}
            {choice('mentions')}
            {choice('overdue')}
            {choice('status')}
            {choice('stock')}
          </SettingsGroup>
          {canUseMessages(account) && <MessageSettings />}
          <SettingsGroup title={t('preferences.ways')} help={t('preferences.waysHelp')}>
            {choice('email')}
          </SettingsGroup>
        </VStack>
      )}
    </Page>
  );
}
