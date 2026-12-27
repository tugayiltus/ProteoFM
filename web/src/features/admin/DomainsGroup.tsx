import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useForm } from '../../shell/useForm';
import { useChange, useOrgId, useRefresh, type Connection } from './connections';

/** The mail domains for which the sign-in page offers the connection. */
export function DomainsGroup({ connection: { id, domains } }: { connection: Connection }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const put = (domain: string, isDefault: boolean) => unwrap(api.PUT('/api/v1/orgs/{orgId}/auth-providers/{id}/domains/{domain}', {
    params: { path: { orgId, id, domain } },
    body: { isDefault },
  }));
  const change = useChange(({ domain, isDefault }: { domain: string; isDefault: boolean }) => put(domain, isDefault));
  const form = useForm({
    initial: { domain: '' },
    required: ['domain'],
    submit: async ({ domain }) => {
      await put(domain.trim(), false);
      form.clear();
      await refresh();
    },
  });
  return (
    <SettingsGroup title={t('providers.domains')} help={t('providers.domainsHelp')}>
      <ProblemBanner error={change.error} />
      {domains.length === 0 && <Text type="body">{t('providers.noDomains')}</Text>}
      {domains.length > 0 && (
        <List hasDividers>
          {domains.map(({ domain, isDefault, isVerified }) => (
            <ListItem
              key={domain}
              label={domain}
              description={
                <VStack gap={2}>
                  <Text type="supporting" color="secondary">{t(isVerified ? 'providers.verified' : 'providers.unverified')}</Text>
                  <CheckboxInput
                    label={t('providers.domainDefault')}
                    value={isDefault}
                    isLoading={change.isPending && change.variables.domain === domain}
                    onChange={(checked) => change.mutate({ domain, isDefault: checked })}
                  />
                </VStack>
              }
              endContent={
                <ConfirmButton
                  label={t('providers.removeDomain', { domain })}
                  question={t('providers.removeDomainConfirm', { domain })}
                  onConfirm={async () => {
                    await unwrap(api.DELETE('/api/v1/orgs/{orgId}/auth-providers/{id}/domains/{domain}', { params: { path: { orgId, id, domain } } }));
                    await refresh();
                  }}
                >
                  {t('common.remove')}
                </ConfirmButton>
              }
            />
          ))}
        </List>
      )}
      <form {...form.formProps}>
        <VStack gap={3}>
          <ProblemBanner error={form.error} />
          <TextInput {...form.field('domain')} label={t('providers.domain')} autoComplete="off" />
          <HStack><Button label={t('providers.addDomain')} type="submit" isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </SettingsGroup>
  );
}
