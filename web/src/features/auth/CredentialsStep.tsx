import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError, api, unwrap } from '../../api/client';
import { useSession } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SecondFactorField } from '../../shell/SecondFactorField';
import { secondFactorOf, type SecondFactor } from '../../shell/secondFactorOf';
import { useForm } from '../../shell/useForm';
import type { Identity, Provider } from './SignInPage';

interface Props {
  identity: Identity;
  providers: Provider[];
  directory: Provider | undefined;
  next: string;
  onDirectory: (provider: Provider | undefined) => void;
  onBack: () => void;
}

const needsSecondFactor = (error: unknown) => error instanceof ApiError && error.code === 'auth.mfa_required';

/** This address goes to the server and to its log. */
const withoutHash = (path: string) => path.replace(/#.*$/, '');

/** The password of the account or of a directory, then the second factor if the account has one. */
export function CredentialsStep({ identity, providers, directory, next, onDirectory, onBack }: Props) {
  const { t } = useTranslation();
  const { enter } = useSession();
  const [factor, setFactor] = useState<SecondFactor>();
  const form = useForm({
    initial: { login: '', password: '', code: '', recoveryCode: '' },
    required: [...(directory ? ['login' as const] : []), 'password', ...(factor ? [factor] : [])],
    submit: async (values) => {
      const secret = { password: values.password, ...secondFactorOf(values) };
      try {
        await unwrap(directory
          ? api.POST('/api/v1/auth/ldap/{providerId}/sign-in', {
            params: { path: { providerId: directory.id } },
            body: { login: values.login.trim(), ...secret },
          })
          : api.POST('/api/v1/auth/local/sign-in', { body: { ...identity, ...secret } }));
      } catch (error) {
        if (!needsSecondFactor(error)) {
          throw error;
        }

        setFactor('code');
        return;
      }

      await enter(next);
    },
  });

  return (
    <VStack gap={4} hAlign="stretch">
      <form {...form.formProps}>
        <VStack gap={4} hAlign="stretch">
          <ProblemBanner error={form.error} />
          {factor
            ? (
              <>
                <Text type="body">{t('signIn.codeIntro')}</Text>
                <SecondFactorField form={form} kind={factor} onKindChange={setFactor} hasAutoFocus />
              </>
            )
            : (
              <>
                {directory && (
                  <TextInput {...form.field('login')} label={t('field.directoryLogin')} autoComplete="username" size="lg" hasAutoFocus />
                )}
                <TextInput
                  {...form.field('password')}
                  label={directory ? t('field.directoryPassword', { name: directory.name }) : t('field.password')}
                  type="password"
                  autoComplete="current-password"
                  size="lg"
                  hasAutoFocus={!directory}
                />
              </>
            )}
          <Button label={t('signIn.submit')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        </VStack>
      </form>
      {!factor && !directory && providers.length > 0 && (
        <>
          <Divider label={t('signIn.providers')} />
          {providers.map((provider) => {
            const label = t('signIn.continueWith', { name: provider.name });
            return provider.kind === 'Oidc'
              ? (
                <Button
                  key={provider.id}
                  label={label}
                  href={`/api/v1/auth/oidc/${provider.id}/challenge?returnUrl=${encodeURIComponent(withoutHash(next))}`}
                />
              )
              : <Button key={provider.id} label={label} onClick={() => onDirectory(provider)} />;
          })}
        </>
      )}
      <Button
        label={t(directory ? 'signIn.otherWay' : 'signIn.change')}
        variant="ghost"
        onClick={directory ? () => onDirectory(undefined) : onBack}
      />
    </VStack>
  );
}
