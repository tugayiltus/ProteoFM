import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { RuleDialog } from './RuleDialog';
import { RuleRuns } from './RuleRuns';
import { RuleState } from './RuleState';
import { RuleSummary } from './RuleSummary';
import { RuleTrialView } from './RuleTrialView';
import { RuleVersions } from './RuleVersions';
import { useRule, useRuleChanges, WORKFLOWS_ADDRESS, type AutomationRule } from './workflows';

function RuleParts({ rule }: { rule: AutomationRule }) {
  const { t } = useTranslation();
  const changes = useRuleChanges();
  const [open, setOpen] = useState<'edit' | 'publish' | null>(null);
  const trial = useMutation({
    mutationFn: async ({ version, definition }: AutomationRule) => ({ version, result: await changes.simulate(definition) }),
  });
  const publish = useMutation({
    mutationFn: changes.publish,
    onSettled: () => {
      setOpen(null);
      return changes.refresh();
    },
  });
  // Only a stopped rule loses its button.
  useFocusAfter(rule.isActive);
  return (
    <>
      <VStack gap={4}>
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Heading level={3} accessibilityLevel={2}>{t('workflows.rules.draft')}</Heading>
          <RuleState rule={rule} />
        </HStack>
        <RuleSummary definition={rule.definition} />
        <Text type="supporting">{t('workflows.rules.tryHelp')}</Text>
        <ProblemBanner error={trial.error ?? publish.error} />
        <HStack gap={2} wrap="wrap">
          <Button label={t('workflows.rules.try')} isLoading={trial.isPending} onClick={() => trial.mutate(rule)} />
          <Button label={t('workflows.rules.edit')} onClick={() => setOpen('edit')} />
          <Button
            label={t('workflows.rules.publish')}
            variant="primary"
            onClick={() => {
              publish.reset();
              setOpen('publish');
            }}
          />
          {rule.isActive && (
            <ConfirmButton
              label={t('workflows.rules.stop')}
              question={t('workflows.rules.stopQuestion')}
              // Also after a refusal, because then somebody else has changed the rule.
              onConfirm={() => changes.disable(rule).finally(changes.refresh)}
            />
          )}
        </HStack>
        {/* The result belongs to the draft that was tried, not to a later one. */}
        {trial.data && trial.data.version === rule.version && (
          <VStack gap={2}>
            <Heading level={3} accessibilityLevel={2}>{t('workflows.rules.trial')}</Heading>
            <RuleTrialView trial={trial.data.result} />
          </VStack>
        )}
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('workflows.rules.versions')}</Heading>
        <RuleVersions id={rule.id} />
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('workflows.rules.runs')}</Heading>
        <RuleRuns id={rule.id} />
      </VStack>
      {open === 'edit' && <RuleDialog source={rule} onClose={() => setOpen(null)} />}
      <AlertDialog
        isOpen={open === 'publish'}
        onOpenChange={() => setOpen(null)}
        title={t('workflows.rules.publish')}
        description={t('workflows.rules.publishQuestion')}
        actionLabel={t('workflows.rules.publish')}
        actionVariant="primary"
        cancelLabel={t('common.cancel')}
        isActionLoading={publish.isPending}
        onAction={() => publish.mutate(rule)}
      />
    </>
  );
}

/** One rule: its draft with the trial, its versions, and what it did. */
export default function RulePage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useRule(id);
  return (
    <Page title={data?.name ?? t('workflows.rules.name')} actions={<Link href={WORKFLOWS_ADDRESS}>{t('workflows.rules.toRules')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <RuleParts key={data.id} rule={data} />}
    </Page>
  );
}
