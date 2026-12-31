import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { InsightFact } from './insights';

/** The server also names each question without an answer as a fact. The page lists those apart. */
const UNANSWERED_KEY = 'open';

/** Sentences below each other, in the language in which they were written. */
export function Sentences({ label, language, texts }: { label: string; language: string; texts: readonly string[] }) {
  return (
    <List aria-label={label} listStyle="disc" density="compact">
      {/* Two sentences can be the same, and their order never changes. */}
      {texts.map((text, index) => (
        <ListItem key={index} label={<Text style={{ overflowWrap: 'anywhere' }}><span lang={language}>{text}</span></Text>} />
      ))}
    </List>
  );
}

/** What the server read in the data itself. A question that nobody has answered stands apart, so that nobody takes it for done. */
export function InsightFacts({ facts, unanswered, language }: { facts: readonly InsightFact[]; unanswered: readonly string[]; language: string }) {
  const { t } = useTranslation();
  const known = facts.filter(({ key }) => key !== UNANSWERED_KEY).map(({ text }) => text);
  return (
    <>
      <SettingsGroup title={t('insights.facts')} help={t('insights.factsHelp')}>
        {known.length > 0 ? <Sentences label={t('insights.facts')} language={language} texts={known} /> : <Text>{t('insights.noFacts')}</Text>}
      </SettingsGroup>
      {unanswered.length > 0 && (
        <SettingsGroup title={t('insights.unanswered')} help={t('insights.unansweredHelp')}>
          <Sentences label={t('insights.unanswered')} language={language} texts={unanswered} />
        </SettingsGroup>
      )}
    </>
  );
}
