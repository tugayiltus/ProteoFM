import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { readCode } from '../invitations/invitationLink';
import { GuestRequest } from './GuestRequest';
import { guestPlace } from './guests';

function Place({ code }: { code: string }) {
  const { t } = useTranslation();
  const { data, error, refetch, isFetching } = useQuery(guestPlace(code));
  // A form that is already there stays, whatever a later reading says.
  if (data) {
    return <GuestRequest code={code} place={data} />;
  }

  return error
    ? (
      <ProblemBanner
        error={error}
        endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
      />
    )
    : <Spinner label={t('common.loading')} />;
}

/** What the link or the label of a place opens for a person without an account. */
export default function NewGuestRequestPage() {
  const { t } = useTranslation();
  const code = readCode(useLocation().hash);
  return (
    <PublicPage title={t('guests.title')}>
      {code ? <Place key={code} code={code} /> : <Banner status="warning" container="card" title={t('join.linkMissing')} />}
    </PublicPage>
  );
}
