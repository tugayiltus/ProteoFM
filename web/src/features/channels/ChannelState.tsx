import { Badge } from '@astryxdesign/core/Badge';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { ChannelItem } from './channels';

/** Whether a channel sends its values, always in words. */
export function ChannelState({ channel: { source, isActive, isSilent, lastSampleAt } }: { channel: ChannelItem }) {
  const { t } = useTranslation();
  if (!isActive) {
    return <Badge label={t('channels.outOfUse')} />;
  }

  if (source === 'Manual') {
    return <Text>{t('channels.byHand')}</Text>;
  }

  if (isSilent) {
    return <Badge variant="warning" label={t('channels.silent')} />;
  }

  return <Text>{t(lastSampleAt ? 'channels.sends' : 'channels.waits')}</Text>;
}
