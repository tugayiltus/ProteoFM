import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useAnnounce } from '@astryxdesign/core/hooks';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { InsightDecision } from './InsightDecision';
import { InsightFacts, Sentences } from './InsightFacts';
import { InsightScope } from './InsightScope';
import { newInsightAddress, subjectOfRun, useInsight, type InsightItem } from './insights';

/** Says why there is no explanation yet, or why there will be none. */
function StateNotice({ state }: Pick<InsightItem, 'state'>) {
  const { t } = useTranslation();
  if (state === 'Done') {
    return null;
  }

  if (state === 'Waiting') {
    return <HStack><Spinner label={t('insights.states.Waiting')} /></HStack>;
  }

  return (
    <Banner
      role="status" status={state === 'Failed' || state === 'Refused' ? 'warning' : 'info'} container="card"
      title={t(`insights.states.${state}`)} description={t(`insights.states.${state}Help`)}
    />
  );
}

/** What the machine made of the facts. It has a part of its own, so that nobody reads it as a fact. */
function Explanations({ item: { explanations, language } }: { item: InsightItem }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('insights.possible')} help={t('insights.possibleHelp')}>
      <VStack gap={2}>
        <HStack><Badge variant="warning" label={t('insights.unchecked')} /></HStack>
        <Sentences label={t('insights.possible')} language={language} texts={explanations} />
      </VStack>
    </SettingsGroup>
  );
}

function Details({ item }: { item: InsightItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { state, facts, unanswered, language, unit, readAt, createdAt, model, promptVersion, explanations } = item;
  const subject = subjectOfRun(item);
  const more = [
    { label: t('insights.askedAt'), value: dateTime(createdAt) },
    { label: t('insights.model'), value: model ?? '–' },
    { label: t('insights.promptVersion'), value: String(promptVersion) },
  ];
  return (
    <>
      <StateNotice state={state} />
      <InsightScope subject={subject} unit={unit} readAt={readAt} more={more} />
      <InsightFacts facts={facts} unanswered={unanswered} language={language} />
      {explanations.length > 0 && <Explanations item={item} />}
      <InsightDecision item={item} />
      {state !== 'Waiting' && <HStack><Button label={t('insights.again')} href={newInsightAddress(subject)} /></HStack>}
    </>
  );
}

/** One run: what it was about, the facts, and apart from them what a machine made of them. */
export default function InsightPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useInsight(id);
  const announce = useAnnounce();
  const state = data?.state;
  const last = useRef(state);
  useEffect(() => {
    // The other ends of a run stand in a notice that is read out by itself.
    if (last.current === 'Waiting' && state === 'Done') {
      announce(t('insights.ready'));
    }

    last.current = state;
  }, [announce, state, t]);
  return (
    <Page title={t('insights.run')}>
      <ProblemBanner error={error} />
      {data && <Details item={data} />}
      {!data && !error && <HStack><Spinner label={t('common.loading')} /></HStack>}
    </Page>
  );
}
