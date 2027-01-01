import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { READABLE_WIDTH } from '../../shell/groupForm';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import { AUTOMATIC_WORK } from '../findings/findings';
import { allFields, isOfType, labelOf, type Field } from '../procedures/definition';
import { procedureAddress, useProcedure, useVersion } from '../procedures/procedures';
import { holdRuleKey, useHoldRule, type HoldRule } from './holds';

interface Props {
  procedureId: string;
  rule: HoldRule;
  /** The questions that can name a batch or a product: a text, typed or scanned. */
  names: Field[];
  isSaved: boolean;
  onSaved: (isSaved: boolean) => void;
}

function RuleForm({ procedureId, rule, names, isSaved, onSaved }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: holdRuleKey(orgId, procedureId) });
  // A question that the newest version does not have any more must be chosen again.
  const known = (id: string | null) => (id && names.some((field) => field.id === id) ? id : '');
  const form = useForm({
    initial: {
      trigger: rule.trigger, batchFieldId: known(rule.batchFieldId), productFieldId: known(rule.productFieldId), isolationTitle: rule.isolationTitle ?? '',
    },
    required: ['trigger', 'batchFieldId', 'isolationTitle'],
    submit: async ({ trigger, batchFieldId, productFieldId, isolationTitle }) => {
      onSaved(false);
      const body = {
        version: rule.version, trigger: oneOf(AUTOMATIC_WORK, trigger) ?? rule.trigger, batchFieldId, productFieldId: productFieldId || null,
        isolationTitle: isolationTitle.trim(),
      };
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/procedures/{id}/hold-rule', { params: { path: { orgId, id: procedureId } }, body }));
      onSaved(true);
      await refresh();
    },
  });
  const options = names.map((field) => ({ value: field.id, label: labelOf(field) }));
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6} width="100%" maxWidth={READABLE_WIDTH}>
        {isSaved && !form.isUnsaved && <Done text={t('common.saved')} />}
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) ? <Button label={t('common.reload')} onClick={() => void refresh()} /> : undefined}
        />
        <RadioList
          label={t('holdRule.trigger')}
          description={t('holdRule.triggerHelp')}
          value={form.values.trigger}
          onChange={(value) => form.set('trigger', value)}
        >
          {AUTOMATIC_WORK.map((value) => <RadioListItem key={value} value={value} label={t(`findings.automatic.${value}`)} />)}
        </RadioList>
        <Selector {...form.field('batchFieldId')} label={t('holdRule.batchQuestion')} description={t('holdRule.batchHelp')} placeholder={t('common.choose')} options={options} />
        <Selector
          {...form.field('productFieldId')}
          label={t('holdRule.productQuestion')}
          options={[{ value: '', label: t('holdRule.noProduct') }, ...options]}
        />
        <TextInput {...form.field('isolationTitle')} label={t('holdRule.isolationTitle')} description={t('holdRule.isolationHelp')} />
        <HStack><Button label={t('common.save')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

function Rule({ id }: { id: string }) {
  const { t } = useTranslation();
  const [isSaved, setIsSaved] = useState(false);
  const procedure = useProcedure(id);
  const number = procedure.data?.publishedNumber ?? null;
  const version = useVersion(id, number);
  const rule = useHoldRule(id);
  const error = procedure.error ?? version.error ?? rule.error;
  const names = version.data && allFields(version.data.definition).filter((field) => isOfType(field, 'text', 'barcode'));
  const isUseless = (procedure.data && number === null) || names?.length === 0;
  return (
    <Page
      title={t('holdRule.title')}
      actions={<Link href={procedureAddress(id)}>{procedure.data?.title ?? t('procedures.title')}</Link>}
    >
      <ProblemBanner error={error} />
      {!error && !isUseless && !(names && rule.data) && <Spinner label={t('common.loading')} />}
      {!error && isUseless && <EmptyState title={t('holdRule.noQuestion')} description={t('holdRule.noQuestionHelp')} headingLevel={2} />}
      {/* The form starts again with the saved values, also after somebody else has changed them. */}
      {!isUseless && names && rule.data && (
        <RuleForm key={rule.data.version} procedureId={id} rule={rule.data} names={names} isSaved={isSaved} onSaved={setIsSaved} />
      )}
    </Page>
  );
}

/** When the inspections of one procedure hold a batch back. */
export default function HoldRulePage() {
  const { id = '' } = useParams();
  return <Rule key={id} id={id} />;
}
