import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAmounts } from '../reports/useAmounts';
import { useFailedCount } from './integrations';

/** How many entries of a connection wait for a decision. The list of connections does not carry the number itself. */
export function FailedCount({ connectionId }: { connectionId: string }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const { data, error } = useFailedCount(connectionId);
  if (error) {
    return <Text color="secondary">{t('integrations.failedUnknown')}</Text>;
  }

  if (data === undefined) {
    return <Text color="secondary">{t('common.loading')}</Text>;
  }

  return data === 0 ? <Text color="secondary">{t('integrations.failedNone')}</Text> : <Text weight="semibold">{count(data)}</Text>;
}
