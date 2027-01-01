import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import en from '../../i18n/locales/en.json';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useChange, useOrgId, type Connection } from './connections';

type Reason = keyof typeof en.providerTest;

const isReason = (code: string): code is Reason => code in en.providerTest;

/** Tries the stored settings. The answer names the problem, but never what the other side has sent. */
export function TestGroup({ connection, isBlocked }: { connection: Connection; isBlocked: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [login, setLogin] = useState('');
  const sampleLogin = login.trim() || null;
  const test = useChange(() => unwrap(api.POST('/api/v1/orgs/{orgId}/auth-providers/{id}/test', {
    params: { path: { orgId, id: connection.id } },
    body: { sampleLogin },
  })));
  const code = test.data?.code ?? '';
  const sample = test.data?.sample;
  return (
    <SettingsGroup title={t('providers.testTitle')} help={t('providers.testHelp')}>
      <form
        onSubmit={(event: SyntheticEvent) => {
          event.preventDefault();
          // Enter in the field sends the form also while the button is off.
          if (!isBlocked) {
            test.mutate();
          }
        }}
      >
        <VStack gap={4}>
          {connection.kind === 'Ldap' && (
            <TextInput
              label={t('providers.sampleLogin')}
              description={t('providers.sampleLoginHelp')}
              value={login}
              onChange={setLogin}
              autoComplete="off"
              isOptional
            />
          )}
          {isBlocked && <Text color="secondary">{t('providers.testAfterSave')}</Text>}
          <HStack><Button label={t('providers.test')} type="submit" isLoading={test.isPending} isDisabled={isBlocked} /></HStack>
          <ProblemBanner error={test.error} />
          {test.data?.passed && <Done text={t('providers.testPassed')} />}
          {test.data && code !== '' && (
            <Banner
              role="alert"
              status={test.data.passed ? 'warning' : 'error'}
              container="card"
              title={test.data.passed ? t('providers.preview') : t('providers.testFailed')}
              description={isReason(code) ? t(`providerTest.${code}`, { code }) : t('providerTest.unknown', { code })}
            />
          )}
          {sample && (
            <MetadataList label={HALF_FOR_LABELS} title={t('providers.preview')}>
              <MetadataListItem label={t('providers.previewName')}>{sample.displayName ?? '–'}</MetadataListItem>
              <MetadataListItem label={t('providers.previewEmail')}>{sample.email ?? '–'}</MetadataListItem>
              <MetadataListItem label={t('providers.subjectId')}>{sample.subjectId}</MetadataListItem>
            </MetadataList>
          )}
        </VStack>
      </form>
    </SettingsGroup>
  );
}
