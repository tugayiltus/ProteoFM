import { Button } from '@astryxdesign/core/Button';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import { AUTOMATIC_WORK, ruleKey } from './findings';

type Rule = components['schemas']['FindingRuleItem'];

function RuleForm({ rule, isSaved, onSaved }: { rule: Rule; isSaved: boolean; onSaved: (isSaved: boolean) => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: ruleKey(orgId) });
  const form = useForm({
    initial: { automaticWork: rule.automaticWork },
    required: ['automaticWork'],
    submit: async (values) => {
      onSaved(false);
      const body = { version: rule.version, automaticWork: oneOf(AUTOMATIC_WORK, values.automaticWork) ?? rule.automaticWork };
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/finding-rule', { params: { path: { orgId } }, body }));
      onSaved(true);
      await refresh();
    },
  });
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        {isSaved && !form.isUnsaved && <Done text={t('common.saved')} />}
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) ? <Button label={t('common.reload')} onClick={() => void refresh()} /> : undefined}
        />
        <RadioList
          label={t('findings.automaticWork')}
          description={t('findings.ruleHelp')}
          value={form.values.automaticWork}
          onChange={(value) => form.set('automaticWork', value)}
        >
          {AUTOMATIC_WORK.map((value) => <RadioListItem key={value} value={value} label={t(`findings.automatic.${value}`)} />)}
        </RadioList>
        <HStack><Button label={t('common.save')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

/** When the product opens corrective work by itself. */
export default function FindingRulePage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [isSaved, setIsSaved] = useState(false);
  const { data, error } = useQuery({
    queryKey: ruleKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/finding-rule', { params: { path: { orgId } } })),
  });
  return (
    <Page title={t('nav.findingRule')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {/* The form starts again with the saved value, also after somebody else has changed it. */}
      {data && <RuleForm key={data.version} rule={data} isSaved={isSaved} onSaved={setIsSaved} />}
    </Page>
  );
}
