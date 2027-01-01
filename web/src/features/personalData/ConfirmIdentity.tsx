import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { ConfirmForm, type ConfirmFormProps } from '../profile/ConfirmForm';
import { securityKey } from '../profile/security';

type Proof = components['schemas']['IdentityConfirmationRequest'];

interface Props extends Pick<ConfirmFormProps, 'action' | 'isDestructive' | 'hasAutoFocus'> {
  /** Whether a password of the account is needed even after a sign-in at a provider. */
  needsPassword?: boolean;
  onConfirm: (proof: Proof) => Promise<unknown>;
  onCancel: () => void;
}

/** Asks for the password. Who signed in at a provider and has none to give is confirmed by that provider. */
export function ConfirmIdentity({ needsPassword = false, onConfirm, onCancel, ...look }: Props) {
  const { t } = useTranslation();
  const { provider } = useSignedIn();
  const { data: security, error } = useQuery({
    queryKey: securityKey,
    queryFn: () => unwrap(api.GET('/api/v1/profile/security')),
  });
  if (!security) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  if (provider && !(needsPassword && security.hasPassword)) {
    return <ConfirmWithoutPassword onConfirm={onConfirm} onCancel={onCancel} {...look} />;
  }

  return (
    <ConfirmForm
      {...look}
      hasSecondFactor={security.mfaEnabled}
      onConfirm={({ password, code, recoveryCode }) => onConfirm({ password, code, recoveryCode })}
      onCancel={onCancel}
    />
  );
}

function ConfirmWithoutPassword({ action, isDestructive = false, onConfirm, onCancel }: Props) {
  const { t } = useTranslation();
  const send = useMutation({ mutationFn: () => onConfirm({ password: null, code: null, recoveryCode: null }) });
  return (
    <VStack gap={4}>
      <ProblemBanner error={send.error} />
      <Text>{t('personalData.confirmQuestion')}</Text>
      <HStack gap={2} wrap="wrap">
        <Button label={action} variant={isDestructive ? 'destructive' : 'primary'} isLoading={send.isPending} onClick={() => send.mutate()} />
        <Button label={t('common.cancel')} variant="ghost" onClick={onCancel} />
      </HStack>
    </VStack>
  );
}
