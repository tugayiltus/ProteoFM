import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { PublicPage } from '../../shell/PublicPage';
import { useForm } from '../../shell/useForm';
import { acceptPath, codeOfLink } from './invitationLink';

/** For a mail program that shows the link but cannot open it, or cuts it. */
export default function OpenInvitationPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const input = useRef<HTMLInputElement>(null);
  const [isWrong, setIsWrong] = useState(false);
  const form = useForm({
    initial: { link: '' },
    required: ['link'],
    submit: async ({ link }) => {
      const code = codeOfLink(link);
      setIsWrong(code === undefined);
      if (code === undefined) {
        input.current?.focus();
      } else {
        await navigate(acceptPath(code));
      }
    },
  });
  const { onChange, ...link } = form.field('link');
  return (
    <PublicPage title={t('invitations.openTitle')} intro={t('invitations.openIntro')}>
      <form {...form.formProps}>
        <VStack gap={4} hAlign="stretch">
          <TextInput
            ref={input}
            {...link}
            {...(isWrong && { status: { type: 'error', message: t('invitations.linkWrong') } })}
            onChange={(value) => {
              setIsWrong(false);
              onChange(value);
            }}
            label={t('invitations.link')} autoComplete="off" size="lg"
          />
          <Button label={t('invitations.open')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        </VStack>
      </form>
    </PublicPage>
  );
}
