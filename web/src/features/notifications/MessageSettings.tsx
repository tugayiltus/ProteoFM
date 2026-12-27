import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Switch } from '@astryxdesign/core/Switch';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { oneOf } from '../assets/assets';
import { useMailPreferences, useMessagePreference, useSaveMailPreferences, useSaveMessagePreference, type MessageChoice } from './notifications';

const CHOICES = ['All', 'Direct', 'Mentions', 'Silent'] as const satisfies readonly MessageChoice[];

/** Which messages make a notification, and whether it also goes out by email. Without email the notification still stands in the app. */
export function MessageSettings() {
  const { t } = useTranslation();
  const messages = useMessagePreference();
  const mail = useMailPreferences();
  const saving = useSaveMessagePreference();
  const mailing = useSaveMailPreferences();
  const chosen = saving.isPending ? saving.variables : messages.data?.messages;
  const mails = mailing.isPending ? mailing.variables : mail.data;
  const error = messages.error ?? mail.error;
  return (
    <SettingsGroup title={t('preferences.messages')} help={t('preferences.messagesHelp')}>
      <ProblemBanner error={error ?? saving.error ?? mailing.error} />
      {(!chosen || !mails) && !error && <Spinner label={t('common.loading')} />}
      {chosen && (
        <RadioList
          label={t('preferences.messageChoice')}
          value={chosen}
          isDisabled={saving.isPending}
          onChange={(value) => {
            const next = oneOf(CHOICES, value);
            if (next) {
              saving.mutate(next);
            }
          }}
        >
          {CHOICES.map((choice) => (
            <RadioListItem key={choice} value={choice} label={t(`preferences.choice.${choice}`)} description={t(`preferences.choiceHelp.${choice}`)} />
          ))}
        </RadioList>
      )}
      {mails && (
        <Switch
          label={t('preferences.messageMail')}
          description={t('preferences.messageMailHelp')}
          value={mails.messages}
          onChange={(value) => mailing.mutate({ ...mails, messages: value })}
          isDisabled={mailing.isPending}
        />
      )}
    </SettingsGroup>
  );
}
