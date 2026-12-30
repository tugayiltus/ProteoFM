import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { WRITTEN } from '../security/desk';
import type { SharingTerms } from './sharing';

/** What the organization has decided about live positions: why, who may look, how often and for how long. */
export function Terms({ terms: { purpose, audience, samplingSeconds, retentionHours } }: { terms: SharingTerms }) {
  const { t } = useTranslation();
  return (
    <MetadataList label={{ position: 'top' }}>
      <MetadataListItem label={t('sharing.purpose')}><Text style={WRITTEN}>{purpose}</Text></MetadataListItem>
      <MetadataListItem label={t('sharing.audience')}>{t(`sharing.audienceOf.${audience}`)}</MetadataListItem>
      <MetadataListItem label={t('sharing.sampling')}>{t('sharing.every', { count: samplingSeconds })}</MetadataListItem>
      <MetadataListItem label={t('sharing.retention')}>{t('sharing.keptFor', { count: retentionHours })}</MetadataListItem>
    </MetadataList>
  );
}
