import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { leaveTo } from '../../leave';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { ConfirmForm, type Confirmation } from './ConfirmForm';
import type { AccountSecurity } from './security';

type Provider = components['schemas']['ProviderChoice'];

const identitiesKey = ['profile', 'identities'] as const;

/** The connections of the organization with which this person signs in as well. */
export function IdentitiesGroup({ security }: { security: AccountSecurity }) {
  const { t } = useTranslation();
  const { date } = useDates();
  const { organization, user } = useSignedIn();
  const client = useQueryClient();
  const [chosen, setChosen] = useState<Provider>();
  const [isConnected, setIsConnected] = useState(false);
  const identities = useQuery({
    queryKey: identitiesKey,
    queryFn: () => unwrap(api.GET('/api/v1/profile/identities')),
  });
  const offers = useQuery({
    queryKey: ['profile', 'providers', organization.slug, user.email],
    queryFn: () => unwrap(api.POST('/api/v1/auth/providers/discover', { body: { organization: organization.slug, email: user.email } })),
  });
  const linked = new Set(identities.data?.map((identity) => identity.providerId));
  const free = identities.data ? (offers.data?.providers ?? []).filter((provider) => !linked.has(provider.id)) : [];
  const refresh = () => client.invalidateQueries({ queryKey: identitiesKey });

  const connect = async (provider: Provider, confirmation: Confirmation) => {
    const { login, directoryPassword, ...credentials } = confirmation;
    const path = { providerId: provider.id };
    if (provider.kind === 'Oidc') {
      leaveTo((await unwrap(api.POST('/api/v1/profile/identities/{providerId}', { params: { path }, body: credentials }))).redirectUrl);
      return;
    }

    await unwrap(api.POST('/api/v1/profile/identities/{providerId}/ldap', {
      params: { path },
      body: { ...credentials, login, directoryPassword },
    }));
    await refresh();
    setIsConnected(true);
    setChosen(undefined);
  };

  return (
    <SettingsGroup title={t('security.identitiesTitle')} help={t('security.identitiesHelp')}>
      <ProblemBanner error={identities.error ?? offers.error} />
      {isConnected && <Done text={t('security.connected')} />}
      {identities.isPending && <Spinner label={t('common.loading')} />}
      {identities.data?.length === 0 && <Text type="body">{t('security.identitiesNone')}</Text>}
      {identities.data && identities.data.length > 0 && (
        <List hasDividers>
          {identities.data.map((identity) => (
            <ListItem
              key={identity.id}
              label={identity.providerName}
              description={<Text type="supporting">{t('security.connectedOn', { date: date(identity.createdAt) })}</Text>}
              endContent={
                <ConfirmButton
                  label={t('security.disconnect', { name: identity.providerName })}
                  question={t('security.disconnectConfirm', { name: identity.providerName })}
                  onConfirm={async () => {
                    await unwrap(api.DELETE('/api/v1/profile/identities/{identityId}', { params: { path: { identityId: identity.id } } }));
                    setIsConnected(false);
                    await refresh();
                  }}
                >
                  {t('common.disconnect')}
                </ConfirmButton>
              }
            />
          ))}
        </List>
      )}
      {chosen
        ? (
          <ConfirmForm
            key={chosen.id}
            hasSecondFactor={security.mfaEnabled}
            action={t('security.connect', { name: chosen.name })}
            directory={chosen.kind === 'Ldap' ? chosen.name : undefined}
            onConfirm={(confirmation) => connect(chosen, confirmation)}
            onCancel={() => setChosen(undefined)}
          />
        )
        : (
          <HStack gap={2} wrap="wrap">
            {free.map((provider) => (
              <Button key={provider.id} label={t('security.connect', { name: provider.name })} onClick={() => setChosen(provider)} />
            ))}
          </HStack>
        )}
    </SettingsGroup>
  );
}
