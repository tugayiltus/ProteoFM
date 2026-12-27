import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { ConversationPerson } from './messages';

/** Writes the two facts about a person. Being connected says nothing about the shift, and the other way round. */
export function usePresenceTexts() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return ({ isOnline, lastSeenAt, duty }: ConversationPerson) => ({
    connection: isOnline ? t('messages.online') : lastSeenAt ? t('messages.lastSeen', { when: dateTime(lastSeenAt) }) : t('messages.offline'),
    duty: t(`messages.duty.${duty}`),
  });
}
