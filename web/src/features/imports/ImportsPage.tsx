import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ApiError } from '../../api/client';
import { isAllowed } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { ImportSteps } from './ImportSteps';

const ADDRESS = '/admin/imports';
const FORBIDDEN = new ApiError(403, 'auth.forbidden');

/** Brings many locations, assets or people into the organization from a CSV file. */
export default function ImportsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const navigate = useNavigate();
  const [round, setRound] = useState(0);
  if (!isAllowed(account, 'ImportData')) {
    return <Page title={t('imports.title')}><ProblemBanner error={FORBIDDEN} /></Page>;
  }

  const startAgain = () => {
    setRound(round + 1);
    // Moves the focus to the title, because the button is gone.
    void navigate(ADDRESS);
  };
  return (
    <Page title={t('imports.title')}>
      <Text type="supporting">{t('imports.help')}</Text>
      <ImportSteps key={round} onStartAgain={startAgain} />
    </Page>
  );
}
