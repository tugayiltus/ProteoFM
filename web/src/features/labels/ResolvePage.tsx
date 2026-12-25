import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Navigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, assetRoot } from '../assets/assets';
import { newRequestAddress } from '../requests/requests';
import { SCAN_ADDRESS } from './labels';

/** The address in the QR code of a label. It leads to the asset, or to a request for people who may not open assets. */
export default function ResolvePage() {
  const { t } = useTranslation();
  const { code = '' } = useParams();
  const account = useSignedIn();
  const { data, error } = useQuery({
    queryKey: [...assetRoot(account.organization.id), 'code', code],
    queryFn: () => unwrap(api.GET('/api/v1/labels/{code}', { params: { path: { code } } })),
    // A label can be revoked at any time, so an earlier answer is not used again.
    gcTime: 0,
  });
  if (data) {
    return <Navigate to={isAllowedSomewhere(account, 'ViewAssets') ? assetAddress(data.assetId) : newRequestAddress(data.assetId)} replace />;
  }

  return (
    <Page title={t('labels.resolveTitle')} actions={<Link href={SCAN_ADDRESS}>{t('labels.again')}</Link>}>
      {error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}
