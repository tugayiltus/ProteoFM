import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import { useSharingHere } from './here';

export const SHARING_ADDRESS = '/profile/location-sharing';

/** Stands above every page while this browser sends the position of the person, so that nobody forgets it. */
export function SharingSign({ orgId }: { orgId: string }) {
  const { t } = useTranslation();
  return useSharingHere(orgId).isSending && (
    <Banner
      role="status"
      status="warning"
      container="section"
      title={t('sharing.sign')}
      endContent={<Button label={t('sharing.show')} variant="ghost" size="sm" href={SHARING_ADDRESS} />}
    />
  );
}
