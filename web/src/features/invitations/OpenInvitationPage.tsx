import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { PublicPage } from '../../shell/PublicPage';
import { useForm } from '../../shell/useForm';
import { acceptPath, codeOfLink } from './invitationLink';

/** For a mail program that shows the link but cannot open it, or cuts it. */
export default function OpenInvitationPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [isWrong, setIsWrong] = useState(false);
  const form = useForm({
    initial: { link: '' },
    required: ['link'],
    submit: async ({ link }) => {
      const code = codeOfLink(link);
      setIsWrong(code === undefined);
      if (code !== undefined) {
        await navigate(acceptPath(code));
      }
    },
  });
  return (
    <PublicPage title={t('invitations.openTitle')} intro={t('invitations.openIntro')}>
      <form {...form.formProps}>
        <VStack gap={4} hAlign="stretch">
          {isWrong && <Banner role="alert" status="error" container="card" title={t('invitations.linkWrong')} />}
          <TextInput {...form.field('link')} label={t('invitations.link')} autoComplete="off" size="lg" />
          <Button label={t('invitations.open')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        </VStack>
      </form>
    </PublicPage>
  );
}
