import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { AssetPicker, DepartmentPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { TargetFields } from '../workOrders/TargetFields';
import { AnswerChoices } from './AnswerChoices';
import { Approvers } from './Approvers';
import { MAX_ANSWERS, MAX_APPROVERS, type Rule, type RuleFaults } from './routing';
import type { RoutingNames } from './useRoutingNames';
import { useServiceForm } from './useServiceForm';

type FaultName =
  | 'name' | 'order' | 'facilityId' | 'categoryId' | 'definitionId' | 'assetId' | 'departmentId' | 'answers' | 'target' | 'estimateMinutes'
  | 'approvers';

interface Props {
  rule: Rule;
  names: RoutingNames;
  faults: RuleFaults;
  /** Grows each time that somebody is led to this rule. */
  visit: number;
  onChange: (rule: Rule) => void;
  onRemove: () => void;
}

/** Writes one rule: when it holds, who gets the work, and who has to agree before that. */
export function RuleEditor({ rule, names, faults, visit, onChange, onRemove }: Props) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const { conditions, result } = rule;
  const { fields, error } = useServiceForm(names, conditions.definitionId ?? null);
  const setCondition = (next: Partial<Rule['conditions']>) => onChange({ ...rule, conditions: { ...conditions, ...next } });
  const setResult = (next: Partial<Rule['result']>) => onChange({ ...rule, result: { ...result, ...next } });
  const textOf = (name: FaultName) => (name in faults ? t(`requestRouting.fault.${name}`, { most: MAX_APPROVERS }) : null);
  const statusOf = (name: FaultName) => {
    const message = textOf(name);
    return message === null ? undefined : { type: 'error' as const, message };
  };
  const status = (name: FaultName) => {
    const found = statusOf(name);
    return found && { status: found };
  };
  const options = (entries: readonly Entry[] | undefined, chosen: string | null | undefined) => {
    const all = (entries ?? []).map(({ id, label }) => ({ value: id, label }));
    // Something that is gone still shows, so that the person sees what to change.
    return chosen && entries && !entries.some(({ id }) => id === chosen) ? [...all, { value: chosen, label: t('requestRouting.gone') }] : all;
  };
  const services = names.services?.filter(({ id, isActive, publishedNumber, categoryId }) => (
    id === conditions.definitionId || (isActive && publishedNumber !== null && (!conditions.categoryId || categoryId === conditions.categoryId))
  )).map(({ id, title }) => ({ id, label: title }));
  const entry = (entries: readonly Entry[] | undefined, id: string | null | undefined): Entry | null => (
    id ? entries?.find((one) => one.id === id) ?? { id, label: t(entries ? 'requestRouting.gone' : 'common.loading') } : null
  );
  const asset = conditions.assetId ? names.asset(conditions.assetId) : null;
  const site = conditions.facilityId ?? (conditions.assetId ? names.facilityOfAsset(conditions.assetId) : null) ?? null;
  const { target } = result;
  const setTarget = (next: Partial<typeof target>) => setResult({ target: { ...target, ...next } });
  const answers = conditions.answers ?? [];
  return (
    <VStack gap={5} role="group" aria-label={rule.name.trim() || t('requestRouting.unnamed')}>
      <HStack gap={3} hAlign="between" vAlign="center" wrap="wrap">
        <Heading ref={heading} tabIndex={-1} level={3} accessibilityLevel={2}>{rule.name.trim() || t('requestRouting.unnamed')}</Heading>
        <Button label={t('requestRouting.remove')} variant="ghost" onClick={onRemove} />
      </HStack>
      <TextInput label={t('requestRouting.name')} value={rule.name} onChange={(name) => onChange({ ...rule, name })} isRequired {...status('name')} />
      <Heading level={4} accessibilityLevel={3}>{t('requestRouting.conditions')}</Heading>
      <Text type="supporting" color="secondary">{t('requestRouting.conditionsHelp')}</Text>
      <Selector
        label={t('members.site')} placeholder={t('requestRouting.any')} value={conditions.facilityId ?? null}
        options={options(names.facilities, conditions.facilityId)}
        onChange={(facilityId) => setCondition({ facilityId, assetId: null })}
        hasClear hasSearch {...status('facilityId')}
      />
      <Selector
        label={t('requests.category')} placeholder={t('requestRouting.any')} value={conditions.categoryId ?? null}
        options={options(names.categories, conditions.categoryId)}
        onChange={(categoryId) => {
          const own = names.services?.find(({ id }) => id === conditions.definitionId);
          setCondition(categoryId && own && own.categoryId !== categoryId ? { categoryId, definitionId: null, answers: [] } : { categoryId });
        }}
        hasClear hasSearch {...status('categoryId')}
      />
      <Selector
        label={t('requestRouting.service')} placeholder={t('requestRouting.any')} value={conditions.definitionId ?? null}
        options={options(services, conditions.definitionId)}
        // An answer belongs to the form of one service.
        onChange={(definitionId) => setCondition({ definitionId, answers: [] })}
        hasClear hasSearch {...status('definitionId')}
      />
      <ProblemBanner error={error} />
      {fields && fields.length > 0 && (
        <VStack gap={3} role="group" aria-label={t('requestRouting.answers')}>
          <Text weight="semibold">{t('requestRouting.answers')}</Text>
          <Text type="supporting" color="secondary">{t('requestRouting.answersHelp', { count: MAX_ANSWERS })}</Text>
          <AnswerChoices
            fields={fields} answers={answers} placeholder={t('requestRouting.any')} most={MAX_ANSWERS}
            onChange={(next) => setCondition({ answers: next })}
          />
        </VStack>
      )}
      {textOf('answers') && (
        <Banner
          status="error" container="card" title={textOf('answers')}
          endContent={<Button label={t('requestRouting.clearAnswers')} onClick={() => setCondition({ answers: [] })} />}
        />
      )}
      {site ? (
        <AssetPicker
          label={t('requests.asset')} placeholder={t('requestRouting.any')} site={site}
          value={conditions.assetId ? asset ?? { id: conditions.assetId, label: t(asset === null ? 'requestRouting.gone' : 'common.loading') } : null}
          onChange={(next) => setCondition({ assetId: next?.id ?? null })}
          status={statusOf('assetId')}
        />
      ) : <Text type="supporting" color="secondary">{t('requestRouting.siteFirst')}</Text>}
      <VStack gap={1} role="group" aria-label={t('requestRouting.requesterDepartment')}>
        <DepartmentPicker
          value={entry(names.departments, conditions.departmentId)}
          onChange={(next) => setCondition({ departmentId: next?.id ?? null })}
          status={statusOf('departmentId')}
        />
        <Text type="supporting" color="secondary">{t('requestRouting.requesterDepartment')}</Text>
      </VStack>
      <Heading level={4} accessibilityLevel={3}>{t('requestRouting.result')}</Heading>
      <VStack gap={4} role="group" aria-label={t('requestRouting.result')}>
        <TargetFields
          site={site}
          field={(name) => (name === 'assigneeId' ? { status: statusOf('target') } : {})}
          target={{
            person: entry(names.personEntries, target.assigneeId),
            team: entry(names.teams, target.teamId),
            department: entry(names.departments, target.departmentId),
            choosePerson: (next) => setTarget({ assigneeId: next?.id ?? null }),
            // Work waits with a team or with a department, never with both.
            chooseTeam: (next) => setTarget({ teamId: next?.id ?? null, ...(next && { departmentId: null }) }),
            chooseDepartment: (next) => setTarget({ departmentId: next?.id ?? null, ...(next && { teamId: null }) }),
          }}
        />
        <EditorNumberInput
          label={t('requestRouting.estimate')} value={result.estimateMinutes ?? null} min={1} isIntegerOnly hasClear
          onChange={(estimateMinutes) => setResult({ estimateMinutes })}
          {...status('estimateMinutes')}
        />
      </VStack>
      <Approvers
        approvers={result.approvers ?? []} people={names.people} site={site} status={statusOf('approvers')}
        onChange={(approvers) => setResult({ approvers })}
      />
    </VStack>
  );
}
