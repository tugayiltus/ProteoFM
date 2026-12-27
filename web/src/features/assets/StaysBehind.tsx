import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';

/** What a move leaves at the old site. It is said before anybody accepts. */
export function StaysBehind({ site, openWork }: { site: string; openWork?: number }) {
  const { t } = useTranslation();
  return (
    <Banner
      status="info"
      title={t('transfers.stays', { site })}
      description={[t('transfers.staysHelp'), openWork !== undefined && t('transfers.openWork', { count: openWork })].filter(Boolean).join(' ')}
    />
  );
}
