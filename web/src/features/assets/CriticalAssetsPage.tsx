import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { CRITICAL_RELIABILITY_ADDRESS } from '../reliability/reliability';
import { AssetList } from './AssetList';

/** The assets in use that the most depends on. */
export default function CriticalAssetsPage() {
  const { t } = useTranslation();
  const canSeeFigures = isAllowedSomewhere(useSignedIn(), 'ViewReports');
  return (
    <Page
      title={t('assets.criticalTitle')}
      actions={(
        <>
          {canSeeFigures && <Link href={CRITICAL_RELIABILITY_ADDRESS}>{t('reliability.criticalTitle')}</Link>}
          <Link href="/assets">{t('assets.all')}</Link>
        </>
      )}
    >
      <AssetList isCritical />
    </Page>
  );
}
