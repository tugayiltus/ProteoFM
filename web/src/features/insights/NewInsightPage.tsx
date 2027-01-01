import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { periodOf } from '../reports/period';
import { InsightFacts } from './InsightFacts';
import { InsightScope } from './InsightScope';
import { isSourceChanged, useInsightPreview, useStartInsight, type InsightSubject } from './insights';

/** Reads the source from the address. One source is explained at a time, so the first one counts. */
function subjectOf({ text, id }: ReturnType<typeof useAddressFilter>): InsightSubject | null {
  const { from, to } = periodOf(text);
  const meterId = id('measurement');
  if (meterId) {
    return { meterId, from, to };
  }

  const inspectionId = id('inspection');
  if (inspectionId) {
    return { inspectionId };
  }

  const reportId = text('report');
  return reportId ? { reportId, from, to, facilityId: id('site'), teamId: id('team'), assetId: id('asset') } : null;
}

function Preview({ subject }: { subject: InsightSubject }) {
  const { t } = useTranslation();
  const { data, error, order, isFetching, refetch } = useInsightPreview(subject);
  const start = useStartInsight();
  const isChanged = isSourceChanged(start.error);
  // The button that read the data again is gone afterwards.
  useFocusAfter(isChanged);
  if (error) {
    return <ProblemBanner error={error} />;
  }

  if (!data) {
    return <HStack><Spinner label={t('common.loading')} /></HStack>;
  }

  const { facts, unanswered, language, unit, readAt, from, to, isEnough, state, prompt, digest } = data;
  const obstacle = isEnough ? (state === 'Waiting' ? null : 'withheld') : 'tooLittle';
  const readAgain = async () => {
    await refetch();
    start.reset();
  };
  return (
    <>
      <Text>{t('insights.previewHelp')}</Text>
      <InsightScope subject={{ ...subject, from, to }} unit={unit} readAt={readAt} />
      <InsightFacts facts={facts} unanswered={unanswered} language={language} />
      {obstacle && (
        <Banner
          role="status" status="info" container="card" title={t(`insights.obstacles.${obstacle}`)} description={t(`insights.obstacles.${obstacle}Help`)}
        />
      )}
      {!obstacle && (
        <SettingsGroup title={t('insights.sent')} help={t('insights.sentHelp')}>
          <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}><span lang={language}>{prompt}</span></Text>
          <VStack gap={2}>
            <ProblemBanner
              error={start.error} texts={{ 'insight.source_changed': t('insights.changedBeforeStart') }}
              endContent={isChanged ? <Button label={t('insights.readAgain')} isLoading={isFetching} onClick={() => void readAgain()} /> : undefined}
            />
            <Unconfirmed error={start.error} />
            {!isChanged && (
              <HStack>
                <Button variant="primary" label={t('insights.start')} isLoading={start.isPending} onClick={() => start.mutate({ order, digest })} />
              </HStack>
            )}
          </VStack>
        </SettingsGroup>
      )}
    </>
  );
}

/** Shows exactly what would be sent. Only a second step sends it, and there is no field for a question. */
export default function NewInsightPage() {
  const { t } = useTranslation();
  const subject = subjectOf(useAddressFilter());
  return (
    <Page title={t('insights.previewTitle')}>
      {subject
        ? <Preview key={JSON.stringify(subject)} subject={subject} />
        : <EmptyState title={t('insights.nothingChosen')} description={t('insights.nothingChosenHelp')} headingLevel={2} />}
    </Page>
  );
}
