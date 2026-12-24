import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { PublicPage } from '../../shell/PublicPage';
import { AccountMailForm } from './AccountMailForm';

export default function ForgotPasswordPage() {
  const { t } = useTranslation();
  return (
    <PublicPage title={t('forgot.title')} intro={t('forgot.intro')}>
      <AccountMailForm
        submitLabel={t('forgot.submit')}
        onSend={(body) => unwrap(api.POST('/api/v1/auth/password/forgot', { body }))}
      />
    </PublicPage>
  );
}
