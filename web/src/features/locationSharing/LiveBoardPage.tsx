import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Navigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useVisible } from '../../shell/useVisible';
import { SiteFilter } from '../reports/SiteFilter';
import { useSitesWith } from '../reports/useSitesWith';
import { LiveBoardView } from './LiveBoardView';

const RIGHTS = ['ViewLiveLocations'] as const;

/**
 * The live positions of one site. Every look is noted for the people on the board, so nothing is read before a site is chosen, and nothing
 * while nobody can see the page. Somebody with one site has no choice to make: the page shows that one.
 */
export default function LiveBoardPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const isVisible = useVisible();
  const { sites, error } = useSitesWith(RIGHTS);
  const site = address.id('site');
  const [only, another] = sites;
  if (!site && only && !another) {
    return <Navigate to={address.linkWith({ site: only.id })} replace />;
  }

  return (
    <Page title={t('nav.liveBoard')}>
      <Text>{t('sharing.boardHelp')}</Text>
      <ProblemBanner error={error} />
      <HStack><SiteFilter address={address} rights={RIGHTS} placeholder={t('common.choose')} /></HStack>
      {!site && <EmptyState headingLevel={2} title={t('sharing.chooseSite')} />}
      {site && isVisible && <LiveBoardView key={site} facilityId={site} />}
    </Page>
  );
}
