import { Spinner } from '@astryxdesign/core/Spinner';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ApiError, api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { IdentitiesGroup } from './IdentitiesGroup';
import { MfaGroup } from './MfaGroup';
import { PasswordGroup } from './PasswordGroup';
import { securityKey } from './security';

const REFUSED = 401;

export default function SecurityPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const refusal = search.get('error');
  const { data: security, error } = useQuery({
    queryKey: securityKey,
    queryFn: () => unwrap(api.GET('/api/v1/profile/security')),
  });
  return (
    <Page title={t('security.title')}>
      {refusal && <ProblemBanner error={new ApiError(REFUSED, refusal)} />}
      <ProblemBanner error={error} />
      {!security && !error && <Spinner label={t('common.loading')} />}
      {security && (
        <>
          <PasswordGroup security={security} />
          {security.hasPassword && <MfaGroup security={security} />}
          {security.hasPassword && <IdentitiesGroup security={security} />}
        </>
      )}
    </Page>
  );
}
