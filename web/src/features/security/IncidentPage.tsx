import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { placeName } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { SEVERITY_COLORS } from '../findings/findings';
import { IncidentReviewDialog } from './IncidentReviewDialog';
import { IncidentTextDialog, type TextStep } from './IncidentTextDialog';
import { WRITTEN } from './desk';
import { INCIDENT_COLORS, INCIDENTS_ADDRESS, useIncident, useIncidentSteps, type IncidentDetails } from './incidents';

type Step = TextStep | 'review';

/** What the person can do about the incident now. */
function Steps({ incident: { item, canReview }, onStep }: { incident: IncidentDetails; onStep: (step: Step) => void }) {
  const { t } = useTranslation();
  if (item.state === 'Closed') {
    return null;
  }

  return (
    <SettingsGroup title={t('incidents.next')} help={t(`incidents.nextHelp.${item.state}`)}>
      <HStack gap={2} wrap="wrap">
        {item.state === 'Open' && (
          <>
            <Button label={t('incidents.respond')} variant="primary" onClick={() => onStep('respond')} />
            <Button label={t('incidents.resolve')} onClick={() => onStep('resolve')} />
          </>
        )}
        {canReview && <Button label={t('incidents.review')} variant="primary" onClick={() => onStep('review')} />}
      </HStack>
    </SettingsGroup>
  );
}

function Facts({ incident: { item, description, resolvedAt, closedAt } }: { incident: IncidentDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const time = (instant: string) => `${dateTimeIn(item.timeZone, instant)} (${item.timeZone})`;
  return (
    <SettingsGroup title={t('incidents.one')}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={INCIDENT_COLORS[item.state]} label={t(`incidents.states.${item.state}`)} />
        <Badge variant={SEVERITY_COLORS[item.severity]} label={t(`assets.${item.severity}`)} />
      </HStack>
      <Text style={WRITTEN}>{description}</Text>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.place')}>{placeName(item.path)}</MetadataListItem>
        <MetadataListItem label={t('incidents.occurredAt')}>{time(item.occurredAt)}</MetadataListItem>
        <MetadataListItem label={t('incidents.reportedAt')}>{time(item.reportedAt)}</MetadataListItem>
        <MetadataListItem label={t('incidents.reportedBy')}>{item.reportedByName ?? t('workPage.formerMember')}</MetadataListItem>
        <MetadataListItem label={t('incidents.holder')}>{item.holderName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('incidents.firstResponse')}>{item.firstResponseAt ? time(item.firstResponseAt) : t('incidents.unanswered')}</MetadataListItem>
        {resolvedAt && <MetadataListItem label={t('incidents.resolvedAt')}>{time(resolvedAt)}</MetadataListItem>}
        {closedAt && <MetadataListItem label={t('incidents.closedAt')}>{time(closedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Evidence({ incident: { id, item, files } }: { incident: IncidentDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const size = useFileSize();
  const { addFile } = useIncidentSteps();
  return (
    <SettingsGroup title={t('incidents.evidence')} help={t('incidents.evidenceHelp')}>
      {files.length === 0 && <Text color="secondary">{t('files.none')}</Text>}
      {files.length > 0 && (
        <List aria-label={t('incidents.evidence')} hasDividers>
          {files.map((one) => (
            <ListItem
              key={one.id}
              label={one.file ? <FileLink file={one.file} /> : t('incidents.fileGone')}
              description={<Text type="supporting">{`${one.addedByName ?? t('workPage.formerMember')}, ${dateTimeIn(item.timeZone, one.addedAt)}`}</Text>}
            />
          ))}
        </List>
      )}
      <Upload
        label={t('files.choose')}
        help={t('files.help', { size: size(MAX_FILE_SIZE) })}
        accept={DOCUMENT_TYPES}
        send={(file) => addFile(id, file)}
        isOffered={item.state !== 'Closed'}
        isRepeatable
      />
    </SettingsGroup>
  );
}

/** Who was told and when. The notices themselves say only that there is an incident. */
function Notices({ incident: { item, notices, nextNoticeAt } }: { incident: IncidentDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <SettingsGroup title={t('incidents.notices')} help={t('incidents.noticesHelp')}>
      {notices.length > 0 && (
        <List aria-label={t('incidents.notices')} hasDividers>
          {notices.map(({ level, recipients, sentAt }) => (
            <ListItem
              key={level}
              label={t(`incidents.levels.${level}`)}
              description={<Text type="supporting">{`${t('incidents.told', { count: recipients })} · ${dateTimeIn(item.timeZone, sentAt)}`}</Text>}
            />
          ))}
        </List>
      )}
      {nextNoticeAt && <Text>{t('incidents.nextNotice', { time: dateTimeIn(item.timeZone, nextNoticeAt) })}</Text>}
      {!nextNoticeAt && <Text color="secondary">{t('incidents.noNextNotice')}</Text>}
    </SettingsGroup>
  );
}

function Entries({ incident: { item, entries } }: { incident: IncidentDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('incidents.entries')}</Heading>
      {entries.length === 0 && <Text color="secondary">{t('incidents.noEntries')}</Text>}
      {entries.length > 0 && (
        <List aria-label={t('incidents.entries')} hasDividers>
          {entries.map(({ id, kind, text, authorName, createdAt }) => (
            <ListItem
              key={id}
              label={t(`incidents.kinds.${kind}`)}
              description={(
                <VStack gap={0}>
                  {text && <Text style={WRITTEN}>{text}</Text>}
                  <Text type="supporting">{`${authorName ?? t('workPage.formerMember')}, ${dateTimeIn(item.timeZone, createdAt)}`}</Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
    </VStack>
  );
}

function Incident({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useIncident(id);
  const [step, setStep] = useState<Step | null>(null);
  const [hasSaved, setHasSaved] = useState(false);
  const open = (next: Step) => {
    setHasSaved(false);
    setStep(next);
  };
  const close = () => setStep(null);
  const saved = () => {
    setHasSaved(true);
    close();
  };
  // A step can take its own button away, and the dialog can close before or after that.
  useFocusAfter(step !== null || data?.item.state === 'Open' || (data?.canReview ?? false));
  return (
    <Page title={data?.item.title ?? t('incidents.one')} actions={<Link href={INCIDENTS_ADDRESS}>{t('incidents.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSaved && <Done text={t('common.saved')} />}
          <Steps incident={data} onStep={open} />
          <DetailColumns facts={<Facts incident={data} />} rest={<Notices incident={data} />}>
            <Evidence incident={data} />
            <Entries incident={data} />
          </DetailColumns>
          {(step === 'respond' || step === 'resolve') && <IncidentTextDialog incident={data} step={step} onSaved={saved} onClose={close} />}
          {step === 'review' && <IncidentReviewDialog incident={data} onSaved={saved} onClose={close} />}
        </VStack>
      )}
    </Page>
  );
}

/** One incident with its evidence, what was done, who was told, and the review. */
export default function IncidentPage() {
  const { id = '' } = useParams();
  return <Incident key={id} id={id} />;
}
