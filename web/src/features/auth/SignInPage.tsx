import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ApiError } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { safePath } from '../../shell/safePath';
import { CredentialsStep } from './CredentialsStep';
import { IdentityStep } from './IdentityStep';

export type Provider = components['schemas']['ProviderChoice'];
export interface Identity { organization: string; email: string }

const REFUSED = 401;

/** Sign-in in two steps: who, and then how. Which ways exist depends on the organization and the mail domain. */
export default function SignInPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const [found, setFound] = useState<{ identity: Identity; providers: Provider[] }>();
  const [directory, setDirectory] = useState<Provider>();
  const next = safePath(search.get('next'));
  const refusal = search.get('error');
  return (
    <PublicPage
      title={directory ? t('signIn.directoryTitle', { name: directory.name }) : t('signIn.title')}
      intro={found ? t('signIn.signedInAs', { ...found.identity }) : t('signIn.intro')}
    >
      {!found && refusal && <ProblemBanner error={new ApiError(REFUSED, refusal)} />}
      {found
        ? (
          <CredentialsStep
            key={directory?.id ?? 'password'}
            identity={found.identity}
            providers={found.providers}
            directory={directory}
            next={next}
            onDirectory={setDirectory}
            onBack={() => {
              setDirectory(undefined);
              setFound(undefined);
            }}
          />
        )
        : (
          <IdentityStep
            organization={search.get('organization') ?? ''}
            onFound={(identity, providers) => setFound({ identity, providers })}
          />
        )}
    </PublicPage>
  );
}
