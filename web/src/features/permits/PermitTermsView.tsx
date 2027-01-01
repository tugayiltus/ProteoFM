import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAllSkills } from '../workforce/workforce';
import type { PermitTerms } from './permits';

const PARTS = ['risks', 'preconditions', 'measures'] as const;

/** What the crew has to know: the risks, what is checked before the start, and how the crew protects itself. */
export function PermitTermsView({ terms, canReadSkills }: { terms: PermitTerms; canReadSkills: boolean }) {
  const { t } = useTranslation();
  return (
    <VStack gap={4}>
      {PARTS.map((part) => (
        <VStack key={part} gap={1}>
          <Heading level={4} accessibilityLevel={3}>{t(`permits.${part}`)}</Heading>
          {terms[part].length === 0 && <Text color="secondary">–</Text>}
          {terms[part].length > 0 && (
            <List aria-label={t(`permits.${part}`)}>
              {terms[part].map((line) => <ListItem key={line} label={<Text style={{ overflowWrap: 'anywhere' }}>{line}</Text>} />)}
            </List>
          )}
        </VStack>
      ))}
      <Text>{t('permits.longest', { count: terms.longestHours })}</Text>
      {terms.skillIds.length > 0 && canReadSkills && <SkillNames ids={terms.skillIds} />}
      {terms.skillIds.length > 0 && !canReadSkills && <Text>{t('permits.needsSkills', { count: terms.skillIds.length })}</Text>}
    </VStack>
  );
}

function SkillNames({ ids }: { ids: readonly string[] }) {
  const { t } = useTranslation();
  const { data, error } = useAllSkills();
  if (error) {
    return <ProblemBanner error={error} />;
  }

  return <Text>{`${t('permits.skills')}: ${ids.map((id) => data?.find((one) => one.id === id)?.name ?? '–').join(', ')}`}</Text>;
}
