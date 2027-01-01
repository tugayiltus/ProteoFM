import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { failedEntriesAddress, useFailedCount } from './integrations';

/** How many entries of a connection wait for a decision, as the way to them. The list of connections does not carry the number itself. */
export function FailedCount({ connectionId }: { connectionId: string }) {
  const { t } = useTranslation();
  const { data, error } = useFailedCount(connectionId);
  if (error) {
    return <Text color="secondary">{t('integrations.failedUnknown')}</Text>;
  }

  if (data === undefined) {
    return <Text color="secondary">{t('common.loading')}</Text>;
  }

  return data === 0
    ? <Text color="secondary">{t('integrations.failedNone')}</Text>
    : <Link href={failedEntriesAddress(connectionId)}>{t('integrations.failedCount', { count: data })}</Link>;
}
