import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { readCode } from '../invitations/invitationLink';
import { useJoinPreview } from './joining';

type JoinPreview = components['schemas']['JoinPreview'];
type RenderStep = (code: string, preview: JoinPreview) => ReactNode;

function Preview({ code, renderStep }: { code: string; renderStep: RenderStep }) {
  const { t } = useTranslation();
  const { data, error, refetch, isFetching } = useJoinPreview(code);
  if (error) {
    return (
      <ProblemBanner
        error={error}
        endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
      />
    );
  }

  if (!data) {
    return <Spinner label={t('common.loading')} />;
  }

  return (
    <>
      <Text type="body">{t('join.joinIntro', { organization: data.organization, facility: data.facility })}</Text>
      {renderStep(code, data)}
    </>
  );
}

/** What both steps of joining share: they read the code and show where it leads. */
export function JoinFrame({ renderStep }: { renderStep: RenderStep }) {
  const { t } = useTranslation();
  const code = readCode(useLocation().hash);
  return (
    <PublicPage title={t('join.joinTitle')}>
      {code
        ? <Preview key={code} code={code} renderStep={renderStep} />
        : <Banner status="warning" container="card" title={t('join.linkMissing')} />}
    </PublicPage>
  );
}
