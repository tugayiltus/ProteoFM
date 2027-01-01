import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { STATUS_COLORS } from '../requests/requests';
import { readKey, useGuestStatus } from './guests';

function State({ trackingKey }: { trackingKey: string }) {
  const { t, i18n } = useTranslation();
  const { data, error, refetch, isFetching } = useGuestStatus(trackingKey);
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

  // Nobody has said in which time zone a guest lives, so the browser decides.
  const sentAt = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(data.createdAt));
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      <MetadataListItem label={t('requests.status')}>
        <Badge variant={STATUS_COLORS[data.status]} label={t(`requests.${data.status}`)} />
      </MetadataListItem>
      <MetadataListItem label={t('requests.service')}>{data.serviceTitle}</MetadataListItem>
      <MetadataListItem label={t('requests.subject')}>{data.title}</MetadataListItem>
      <MetadataListItem label={t('requests.description')}>
        <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{data.description}</Text>
      </MetadataListItem>
      <MetadataListItem label={t('requests.sentAt')}>{sentAt}</MetadataListItem>
    </MetadataList>
  );
}

/** Where the request of a guest stands. The key in the address is the only way to it. */
export default function GuestStatusPage() {
  const { t } = useTranslation();
  const key = readKey(useLocation().hash);
  return (
    <PublicPage title={t('guests.statusTitle')}>
      {key ? <State key={key} trackingKey={key} /> : <Banner status="warning" container="card" title={t('guests.keyMissing')} />}
    </PublicPage>
  );
}
