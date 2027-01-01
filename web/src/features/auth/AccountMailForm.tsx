import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';

interface Props {
  submitLabel: string;
  onSend: (request: components['schemas']['AccountMailRequest']) => Promise<unknown>;
}

/** Asks for a mail to an account. The answer is the same whether the account exists or not. */
export function AccountMailForm({ submitLabel, onSend }: Props) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { organization: '', email: '' },
    required: ['organization', 'email'],
    submit: ({ organization, email }) => onSend({ organization: organization.trim(), email: email.trim() }),
  });
  useFocusAfter(form.isPending);
  return (
    <VStack gap={4} hAlign="stretch">
      {form.isDone
        ? <Done text={t('forgot.sent')} />
        : (
          <form {...form.formProps}>
            <VStack gap={4} hAlign="stretch">
              <ProblemBanner error={form.error} />
              <TextInput
                {...form.field('organization')}
                label={t('field.organization')}
                description={t('field.organizationHelp')}
                autoComplete="organization"
                size="lg"
              />
              <TextInput {...form.field('email')} label={t('field.email')} type="email" autoComplete="username" size="lg" />
              <Button label={submitLabel} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
            </VStack>
          </form>
        )}
      <Link href="/sign-in">{t('forgot.backToSignIn')}</Link>
    </VStack>
  );
}
