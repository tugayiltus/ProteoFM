import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { leaveTo } from '../../leave';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useSignedIn } from '../../shell/useSignedIn';

/** For a person who signed in at a provider: how to show again who they are. It comes first, because it leaves the page. */
export function ProviderCheck() {
  const { t } = useTranslation();
  const { provider } = useSignedIn();
  const start = useMutation({
    mutationFn: async () => leaveTo((await unwrap(api.POST('/api/v1/profile/reauthenticate'))).redirectUrl),
  });
  if (!provider) {
    return null;
  }

  return (
    <SettingsGroup title={t('personalData.checkTitle')} help={t('personalData.checkHelp')}>
      <ProblemBanner error={start.error} />
      {provider.kind === 'Oidc'
        ? <HStack><Button label={t('personalData.check')} isLoading={start.isPending} onClick={() => start.mutate()} /></HStack>
        : <Text>{t('personalData.checkDirectory')}</Text>}
    </SettingsGroup>
  );
}
