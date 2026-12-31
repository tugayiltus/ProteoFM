import { Collapsible } from '@astryxdesign/core/Collapsible';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { usePeriodText } from '../reports/usePeriodText';
import { Sentences } from './InsightFacts';
import { knownFacts, useInsightNotes, type InsightNote, type NoteSource } from './insights';

function Note({ note: { text, writtenBy, writtenAt, readAt, from, to, facts, unanswered } }: { note: InsightNote }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const period = usePeriodText()({ today: false, from, to });
  const time = dateTime(writtenAt);
  return (
    <VStack gap={1}>
      <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{text}</Text>
      <Text type="supporting" color="secondary">
        {[
          writtenBy ? t('insights.acceptedBy', { name: writtenBy, time }) : t('insights.acceptedAt', { time }),
          period && `${period}.`,
          t('reports.asOf', { time: dateTime(readAt) }),
        ].filter(Boolean).join(' ')}
      </Text>
      <Collapsible trigger={t('insights.behindNote', { time })} defaultIsOpen={false}>
        <VStack gap={2}>
          <Sentences label={t('insights.facts')} texts={knownFacts(facts)} />
          {unanswered.length > 0 && (
            <>
              <Text weight="semibold">{t('insights.unanswered')}</Text>
              <Sentences label={t('insights.unanswered')} texts={unanswered} />
            </>
          )}
        </VStack>
      </Collapsible>
    </VStack>
  );
}

/** The notes that people accepted for one source, also after explanations were switched off. Without a note there is nothing to show. */
export function InsightNotes({ source }: { source: NoteSource }) {
  const { t } = useTranslation();
  const { data = [], error } = useInsightNotes(source);
  if (data.length === 0) {
    return <ProblemBanner error={error} />;
  }

  return (
    <SettingsGroup title={t('insights.notes')} help={t(source.reportId ? 'insights.ownNotesHelp' : 'insights.notesHelp')}>
      <VStack gap={4}>
        <ProblemBanner error={error} />
        {data.map((note) => <Note key={note.id} note={note} />)}
      </VStack>
    </SettingsGroup>
  );
}
