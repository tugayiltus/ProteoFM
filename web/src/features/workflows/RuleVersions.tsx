import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { RuleSummary } from './RuleSummary';
import { useRuleVersions } from './workflows';

/** The published versions as they were. None of them ever changes. */
export function RuleVersions({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { data, error } = useRuleVersions(id);
  return (
    <VStack gap={2}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('workflows.rules.versionsNone')}</Text>}
      {data?.map(({ id: versionId, number, name, definition, publishedAt, publishedByName }) => (
        <Collapsible key={versionId} trigger={t('workflows.rules.version', { number })} defaultIsOpen={false}>
          <VStack gap={3}>
            <Text weight="semibold">{name}</Text>
            <Text color="secondary">
              {t('workflows.rules.publishedAt', { time: dateTime(publishedAt), name: publishedByName ?? t('workflows.rules.formerMember') })}
            </Text>
            <RuleSummary definition={definition} />
          </VStack>
        </Collapsible>
      ))}
    </VStack>
  );
}
