import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, forgetToken, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { CopyButton } from '../../shell/CopyButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { saveFile } from '../../shell/saveFile';
import { useForm } from '../../shell/useForm';
import { ConfirmForm, type Confirmation } from './ConfirmForm';
import { securityKey, type AccountSecurity } from './security';

type MfaSetup = components['schemas']['MfaSetup'];

const CODES_FILE = 'recovery-codes.txt';
const ACTION_LABELS = { start: 'security.mfaStart', stop: 'security.mfaStop', codes: 'security.newCodes' } as const;

type Step =
  | { name: 'overview'; isStopped?: boolean }
  | { name: 'confirm'; action: 'start' | 'stop' | 'codes' }
  | { name: 'setup'; setup: MfaSetup }
  | { name: 'codes'; codes: string[] };

function SetupForm({ setup, onEnabled, onCancel }: { setup: MfaSetup; onEnabled: (codes: string[]) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { code: '' },
    required: ['code'],
    submit: async ({ code }) => {
      onEnabled((await unwrap(api.POST('/api/v1/profile/mfa/enable', { body: { code: code.trim() } }))).recoveryCodes);
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4}>
        <Heading level={4} accessibilityLevel={3}>{t('security.mfaKey')}</Heading>
        <Text type="body">{t('security.mfaKeyHelp')}</Text>
        <Code>{setup.key}</Code>
        <CopyButton text={setup.key} label={t('security.copyKey')} />
        <Link href={setup.uri}>{t('security.mfaOpenApp')}</Link>
        <ProblemBanner error={form.error} />
        <TextInput {...form.field('code')} label={t('field.code')} autoComplete="one-time-code" inputMode="numeric" hasAutoFocus />
        <HStack gap={2} wrap="wrap">
          <Button label={t('security.mfaEnable')} type="submit" variant="primary" isLoading={form.isPending} />
          <Button label={t('common.cancel')} variant="ghost" onClick={onCancel} />
        </HStack>
      </VStack>
    </form>
  );
}

function RecoveryCodes({ codes, onStored }: { codes: string[]; onStored: () => void }) {
  const { t } = useTranslation();
  const text = codes.join('\n');
  return (
    <VStack gap={4}>
      <UnsavedChanges isUnsaved />
      <Heading level={4} accessibilityLevel={3}>{t('security.codesTitle')}</Heading>
      <Text type="body">{t('security.codesHelp')}</Text>
      <List>{codes.map((code) => <ListItem key={code} label={<Code>{code}</Code>} />)}</List>
      <CopyButton text={text} label={t('security.copyCodes')} />
      <HStack><Button label={t('security.saveCodes')} onClick={() => saveFile(new Blob([text], { type: 'text/plain' }), CODES_FILE)} /></HStack>
      <HStack><Button label={t('security.codesStored')} variant="primary" onClick={onStored} /></HStack>
    </VStack>
  );
}

export function MfaGroup({ security }: { security: AccountSecurity }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const [step, setStep] = useState<Step>({ name: 'overview' });
  const showOverview = () => setStep({ name: 'overview' });

  // The server renews the session with every change of the second factor.
  const refresh = () => {
    forgetToken();
    return client.invalidateQueries({ queryKey: securityKey });
  };
  const showCodes = (codes: string[]) => {
    setStep({ name: 'codes', codes });
    void refresh();
  };

  const confirm = async (action: 'start' | 'stop' | 'codes', { password, code, recoveryCode }: Confirmation) => {
    const body = { password, code, recoveryCode };
    if (action === 'start') {
      setStep({ name: 'setup', setup: await unwrap(api.POST('/api/v1/profile/mfa/setup', { body })) });
    } else if (action === 'codes') {
      showCodes((await unwrap(api.POST('/api/v1/profile/mfa/recovery-codes', { body }))).recoveryCodes);
    } else {
      await unwrap(api.POST('/api/v1/profile/mfa/disable', { body }));
      await refresh();
      setStep({ name: 'overview', isStopped: true });
    }
  };

  return (
    <SettingsGroup title={t('security.mfaTitle')} help={t('security.mfaHelp')}>
      {step.name === 'overview' && (
        <>
          {step.isStopped && <Done text={t('security.mfaStopped')} />}
          <Text type="body">{t(security.mfaEnabled ? 'security.mfaOn' : 'security.mfaOff')}</Text>
          {security.mfaEnabled && <Text type="body">{t('security.codesLeft', { count: security.recoveryCodesLeft })}</Text>}
          <HStack gap={2} wrap="wrap">
            {security.mfaEnabled
              ? (
                <>
                  <Button label={t('security.newCodes')} onClick={() => setStep({ name: 'confirm', action: 'codes' })} />
                  <Button label={t('security.mfaStop')} variant="ghost" onClick={() => setStep({ name: 'confirm', action: 'stop' })} />
                </>
              )
              : <Button label={t('security.mfaStart')} onClick={() => setStep({ name: 'confirm', action: 'start' })} />}
          </HStack>
        </>
      )}
      {step.name === 'confirm' && (
        <ConfirmForm
          hasSecondFactor={security.mfaEnabled}
          action={t(ACTION_LABELS[step.action])}
          isDestructive={step.action !== 'start'}
          onConfirm={(confirmation) => confirm(step.action, confirmation)}
          onCancel={showOverview}
        />
      )}
      {step.name === 'setup' && <SetupForm setup={step.setup} onEnabled={showCodes} onCancel={showOverview} />}
      {step.name === 'codes' && <RecoveryCodes codes={step.codes} onStored={showOverview} />}
    </SettingsGroup>
  );
}
