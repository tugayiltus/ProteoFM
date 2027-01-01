import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { CopyButton } from '../../shell/CopyButton';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { DomainsGroup } from './DomainsGroup';
import { HistoryGroup } from './HistoryGroup';
import { PeopleGroup } from './PeopleGroup';
import { SettingsForm, type NewSettings } from './SettingsForm';
import { TestGroup } from './TestGroup';
import { connectionAddress, useChange, useOrgId, useRefresh, type Connection, type Kind } from './connections';

const ListLink = () => <Link href="/admin/authentication">{useTranslation().t('providers.all')}</Link>;

export function NewConnectionPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefresh();
  const orgId = useOrgId();
  const [kind, setKind] = useState<Kind>('Oidc');
  const create = async (values: NewSettings) => {
    const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/auth-providers', { params: { path: { orgId } }, body: { kind, ...values } }));
    await refresh();
    await navigate(connectionAddress(id));
  };
  return (
    <Page title={t('providers.newTitle')} actions={<ListLink />}>
      <SettingsGroup title={t('providers.settings')}>
        <RadioList label={t('providers.kind')} value={kind} onChange={(value) => setKind(value === 'Ldap' ? 'Ldap' : 'Oidc')}>
          <RadioListItem value="Oidc" label={t('providers.Oidc')} />
          <RadioListItem value="Ldap" label={t('providers.Ldap')} />
        </RadioList>
        <SettingsForm kind={kind} onSave={create} />
      </SettingsGroup>
    </Page>
  );
}

function StateGroup({ connection }: { connection: Connection }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { id, name, isEnabled, isTested, lastSuccessAt } = connection;
  const path = { orgId: useOrgId(), id };
  const refresh = useRefresh();
  const start = useChange(() => unwrap(api.POST('/api/v1/orgs/{orgId}/auth-providers/{id}/enable', { params: { path } })));
  const [ended, setEnded] = useState<number>();
  return (
    <SettingsGroup title={t('providers.state')}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('providers.kind')}>{t(`providers.${connection.kind}`)}</MetadataListItem>
        <MetadataListItem label={t('providers.state')}>{t(isEnabled ? 'providers.enabled' : 'providers.disabled')}</MetadataListItem>
        <MetadataListItem label={t('providers.testTitle')}>{t(isTested ? 'providers.tested' : 'providers.untested')}</MetadataListItem>
        <MetadataListItem label={t('providers.lastSuccess')}>
          {lastSuccessAt ? dateTime(lastSuccessAt) : t('common.never')}
        </MetadataListItem>
      </MetadataList>
      <ProblemBanner error={start.error} />
      {ended !== undefined && <Done text={t('providers.ended', { count: ended })} />}
      <HStack gap={2} wrap="wrap">
        {isEnabled
          ? (
            <ConfirmButton
              label={t('providers.turnOff')}
              question={t('providers.turnOffConfirm', { name })}
              onConfirm={async () => {
                await unwrap(api.POST('/api/v1/orgs/{orgId}/auth-providers/{id}/disable', { params: { path } }));
                await refresh();
              }}
            />
          )
          : <Button label={t('providers.turnOn')} variant="primary" isLoading={start.isPending} onClick={() => start.mutate()} />}
        <ConfirmButton
          label={t('providers.endSessions')}
          question={t('providers.endSessionsConfirm', { name })}
          onConfirm={async () => {
            setEnded((await unwrap(api.POST('/api/v1/orgs/{orgId}/auth-providers/{id}/end-sessions', { params: { path } }))).ended);
            await refresh();
          }}
        />
      </HStack>
    </SettingsGroup>
  );
}

/** The addresses under which the provider reaches the app. The API has the same ones in `OidcEndpoints`. */
function AddressesGroup({ id }: { id: string }) {
  const { t } = useTranslation();
  const { origin } = window.location;
  const provider = `${origin}/api/v1/auth/oidc/${id}`;
  const addresses = [
    { label: t('providers.returnAddress'), address: `${provider}/callback` },
    { label: t('providers.leaveAddress'), address: `${origin}/sign-in` },
    { label: t('providers.endAddress'), address: `${provider}/backchannel-logout` },
  ];
  return (
    <SettingsGroup title={t('providers.addresses')} help={t('providers.addressesHelp')}>
      <MetadataList label={HALF_FOR_LABELS}>
        {addresses.map(({ label, address }) => (
          <MetadataListItem key={address} label={label}>
            <VStack gap={2}>
              <Code>{address}</Code>
              <CopyButton text={address} label={t('common.actionFor', { action: t('common.copy'), name: label })}>{t('common.copy')}</CopyButton>
            </VStack>
          </MetadataListItem>
        ))}
      </MetadataList>
    </SettingsGroup>
  );
}

export function ConnectionPage({ connection }: { connection: Connection }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const [isSaved, setIsSaved] = useState(false);
  const [isUnsaved, setIsUnsaved] = useState(false);
  const save = async (values: NewSettings) => {
    setIsSaved(false);
    await unwrap(api.PUT('/api/v1/orgs/{orgId}/auth-providers/{id}', {
      params: { path: { orgId, id: connection.id } },
      body: { ...values, revision: connection.revision },
    }));
    setIsSaved(true);
    await refresh();
  };
  return (
    <Page title={connection.name} actions={<ListLink />}>
      <StateGroup connection={connection} />
      <SettingsGroup title={t('providers.settings')} help={t('providers.settingsHelp')}>
        <SettingsForm
          key={connection.revision} kind={connection.kind} connection={connection} isSaved={isSaved} onSave={save}
          onUnsavedChange={setIsUnsaved}
        />
      </SettingsGroup>
      {connection.kind === 'Oidc' && <AddressesGroup id={connection.id} />}
      <TestGroup key={connection.revision} connection={connection} isBlocked={isUnsaved} />
      <DomainsGroup connection={connection} />
      <PeopleGroup id={connection.id} />
      <HistoryGroup id={connection.id} />
    </Page>
  );
}
