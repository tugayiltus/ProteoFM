import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Navigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedIn, type Account } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, assetRoot } from '../assets/assets';
import { locationAddress } from '../locations/locations';
import { newRequestAddress, newRequestAtAddress } from '../requests/requests';
import { SCAN_ADDRESS } from './labels';

type LabelDestination = components['schemas']['LabelDestination'];

/** The page of the asset or the location, or a request about it for people who may not open such pages in its site. */
function pageOf(account: Account, { kind, id, facilityId }: LabelDestination) {
  if (kind === 'Asset') {
    return isAllowedIn(account, 'ViewAssets', facilityId) ? assetAddress(id) : newRequestAddress(id);
  }
  return isAllowedIn(account, 'ViewLocations', facilityId) ? locationAddress(id) : newRequestAtAddress(id);
}

/** The address in the QR code of a label. It leads to what the label is attached to. */
export default function ResolvePage() {
  const { t } = useTranslation();
  const { code = '' } = useParams();
  const account = useSignedIn();
  const { data, error } = useQuery({
    queryKey: [...assetRoot(account.organization.id), 'code', code],
    queryFn: () => unwrap(api.GET('/api/v1/labels/{code}/target', { params: { path: { code } } })),
    // A label can be revoked at any time, so an earlier answer is not used again.
    gcTime: 0,
  });
  if (data) {
    return <Navigate to={pageOf(account, data)} replace />;
  }

  return (
    <Page title={t('labels.resolveTitle')} actions={<Link href={SCAN_ADDRESS}>{t('labels.again')}</Link>}>
      {error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}
