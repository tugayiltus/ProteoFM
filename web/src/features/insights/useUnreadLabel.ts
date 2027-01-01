import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';

/** What stands in place of the name of a chosen record that is not there: still loading, could not be read, or refused. */
export function useUnreadLabel() {
  const { t } = useTranslation();
  return (error: Error | null) => t(error ? (isPassing(error) ? 'insights.unreadChoice' : 'insights.hiddenChoice') : 'common.loading');
}
