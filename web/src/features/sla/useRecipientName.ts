import { useTranslation } from 'react-i18next';
import type { EscalationRecipient } from './escalations';

/** The person of the work has a name of its own, the others are called by their role. */
export function useRecipientName() {
  const { t } = useTranslation();
  return (recipient: EscalationRecipient) => t(recipient === 'Assignee' ? 'escalations.assignee' : `members.${recipient}`);
}
