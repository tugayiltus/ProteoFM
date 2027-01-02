import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetList } from './AssetList';
import { TRANSFERS_ADDRESS } from './transfers';

/** All assets in the sites that this person can see. */
export default function AssetsPage() {
  const { t } = useTranslation();
  const canAdd = isAllowedSomewhere(useSignedIn(), 'ManageAssets');
  return (
    <Page
      title={t('assets.title')}
      actions={(
        <>
          {canAdd && <Button label={t('assets.add')} variant="primary" href="/assets/new" />}
          <MoreActions
            items={[
              { label: t('nav.scan'), href: '/scan', isButton: true },
              { label: t('assets.criticalTitle'), href: '/assets/critical' },
              { label: t('transfers.title'), href: TRANSFERS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <AssetList />
    </Page>
  );
}
