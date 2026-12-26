import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { AssetPicker, DepartmentPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { AnswerChoices } from './AnswerChoices';
import { RuleDetails } from './RuleDetails';
import { rankOf, ROUTING_ADDRESS, useRouting, useRoutingPreview, type RoutingSample, type Rule, type RuleAnswer } from './routing';
import { useRoutingNames } from './useRoutingNames';
import { useServiceForm } from './useServiceForm';

const [DRAFT, PUBLISHED] = ['draft', 'published'];
const NO_RULES: readonly Rule[] = [];

const toAnswer = ({ fieldId, optionId, yes }: RuleAnswer): NonNullable<RoutingSample['answers']>[number] => (
  { fieldId, ...(optionId && { optionIds: [optionId] }), ...(typeof yes === 'boolean' && { yes }) }
);

/** Tries the rules with a made-up request. It changes nothing and sends no request. */
export default function RoutingPreviewPage() {
  const { t } = useTranslation();
  const { data: draft, error: draftError } = useRouting();
  const [source, setSource] = useState(DRAFT);
  const [facilityId, setFacilityId] = useState<string | null>(null);
  const [categoryId, setCategoryId] = useState<string | null>(null);
  const [definitionId, setDefinitionId] = useState<string | null>(null);
  const [asset, setAsset] = useState<Entry | null>(null);
  const [department, setDepartment] = useState<Entry | null>(null);
  const [answers, setAnswers] = useState<RuleAnswer[]>([]);
  const sample: RoutingSample | null = facilityId && categoryId ? {
    number: source === PUBLISHED ? draft?.publishedNumber ?? null : null,
    facilityId, categoryId, definitionId, assetId: asset?.id ?? null, departmentIds: department ? [department.id] : [], answers: answers.map(toAnswer),
  } : null;
  const { data, error, isFetching } = useRoutingPreview(sample);
  const names = useRoutingNames(data?.rule ? [data.rule] : NO_RULES);
  const { fields, error: formError } = useServiceForm(names, definitionId);
  const services = (names.services ?? []).filter((service) => service.isActive && service.publishedNumber !== null && service.categoryId === categoryId);
  const optionsOf = (entries: readonly Entry[] | undefined) => (entries ?? []).map(({ id, label }) => ({ value: id, label }));
  const chooseService = (id: string | null) => {
    setDefinitionId(id);
    setAnswers([]);
  };
  return (
    <Page title={t('requestRouting.preview')} actions={<Link href={ROUTING_ADDRESS}>{t('requestRouting.toRules')}</Link>}>
      <ProblemBanner error={draftError ?? names.error} />
      <SettingsGroup title={t('requestRouting.sample')} help={t('requestRouting.previewHelp')}>
        <Selector
          label={t('requestRouting.source')} value={source} onChange={setSource}
          options={[
            { value: DRAFT, label: t('requestRouting.savedRules') },
            ...(draft?.publishedNumber ? [{ value: PUBLISHED, label: t('requestRouting.version', { number: draft.publishedNumber }) }] : []),
          ]}
        />
        <Selector
          label={t('members.site')} placeholder={t('common.choose')} value={facilityId} options={optionsOf(names.facilities)} isRequired hasClear hasSearch
          onChange={(next) => {
            setFacilityId(next);
            setAsset(null);
          }}
        />
        <Selector
          label={t('requests.category')} placeholder={t('common.choose')} value={categoryId} options={optionsOf(names.categories)} isRequired hasClear hasSearch
          onChange={(next) => {
            setCategoryId(next);
            chooseService(null);
          }}
        />
        {services.length > 0 && (
          <Selector
            label={t('requestRouting.service')} placeholder={t('requestRouting.noService')} value={definitionId}
            options={services.map(({ id, title }) => ({ value: id, label: title }))} hasClear hasSearch onChange={chooseService}
          />
        )}
        <ProblemBanner error={formError} />
        {fields && <AnswerChoices fields={fields} answers={answers} placeholder={t('requestRouting.noAnswer')} onChange={setAnswers} />}
        {facilityId && (
          <AssetPicker
            label={t('requests.asset')} placeholder={t('requestRouting.noAsset')} site={facilityId} value={asset} onChange={setAsset} status={undefined}
          />
        )}
        <VStack gap={1} role="group" aria-label={t('requestRouting.requesterDepartment')}>
          <DepartmentPicker value={department} onChange={setDepartment} status={undefined} />
          <Text type="supporting" color="secondary">{t('requestRouting.requesterDepartment')}</Text>
        </VStack>
      </SettingsGroup>
      <SettingsGroup title={t('requestRouting.answerTitle')}>
        <VStack gap={4} role="status" aria-busy={isFetching}>
          {!sample && <Text color="secondary">{t('requestRouting.chooseSample')}</Text>}
          {sample && !data && !error && <Spinner label={t('common.loading')} />}
          {data && !error && !data.rule && <Banner status="info" container="card" title={t('requestRouting.noRule')} />}
          {data?.rule && !error && (
            <>
              <Heading level={3} accessibilityLevel={3}>{data.rule.name}</Heading>
              <Text>{t('requestRouting.why', { count: rankOf(data.rule) })}</Text>
            </>
          )}
        </VStack>
        <ProblemBanner error={error} />
        {data?.rule && !error && <RuleDetails rule={data.rule} names={names} />}
      </SettingsGroup>
    </Page>
  );
}
