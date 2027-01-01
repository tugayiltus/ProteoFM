import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation, useSearchParams } from 'react-router';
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
  /** What was entered last, so that a correction does not start from nothing. */
  const [last, setLast] = useState<Identity>();
  const [directory, setDirectory] = useState<Provider>();
  // A page that has a secret behind the # hands it over there, because no server ever sees that part.
  const { hash } = useLocation();
  const wanted = safePath(search.get('next'));
  const next = wanted.includes('#') ? wanted : wanted + hash;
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
              setLast(found.identity);
              setFound(undefined);
            }}
          />
        )
        : (
          <IdentityStep
            organization={last?.organization ?? search.get('organization') ?? ''}
            email={last?.email ?? ''}
            onFound={(identity, providers) => setFound({ identity, providers })}
          />
        )}
    </PublicPage>
  );
}
