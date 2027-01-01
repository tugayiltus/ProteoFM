import { Banner } from '@astryxdesign/core/Banner';
import { List, ListItem } from '@astryxdesign/core/List';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import en from '../../i18n/locales/en.json';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { fullName, useAllDepartments } from '../departments/departments';
import { useMemberName } from '../members/members';
import { useAllTeams } from '../teams/teams';
import { useDetailOf, type FieldCondition, type FieldRuleFault, type FieldStage } from './fieldRules';

type FieldName = keyof typeof en.fieldRules.field;
const isFieldName = (name: string | null | undefined): name is FieldName => Boolean(name && name in en.fieldRules.field);

/** Why the draft cannot be published because of a condition. */
function faultText(t: TFunction, { kind, field, categoryName }: FieldRuleFault): string {
  if (kind === 'CategoryConflict') {
    return t('fieldRules.fault.CategoryConflict', { category: categoryName ?? '' });
  }

  return (kind === 'MissingField' || kind === 'WrongValue') && isFieldName(field)
    ? t(`fieldRules.fieldFault.${kind}`, { field: t(`fieldRules.field.${field}`) })
    : t(`fieldRules.fault.${kind}`);
}

function GroupNames({ condition: { teamIds, departmentIds } }: { condition: FieldCondition }) {
  const { t } = useTranslation();
  const { data: teams, error: teamsError } = useAllTeams(true);
  const { data: departments, error: departmentsError } = useAllDepartments();
  if (!teams || !departments) {
    return <ProblemBanner error={teamsError ?? departmentsError} />;
  }

  const unknown = t('fieldRules.unknownGroup');
  const names = [
    ...(teamIds ?? []).map((id) => teams.find((team) => team.id === id)?.name ?? unknown),
    ...(departmentIds ?? []).map((id) => {
      const department = departments.find((one) => one.id === id);
      return department ? fullName(department.path, department.name) : unknown;
    }),
  ];
  return <Text type="supporting" color="secondary">{names.join(', ')}</Text>;
}

function PersonName({ id }: { id: string }) {
  const { t } = useTranslation();
  return <Text type="supporting" color="secondary">{useMemberName(id) ?? t('procedures.contents.unknownPerson')}</Text>;
}

function Description({ condition, faults }: { condition: FieldCondition; faults: readonly FieldRuleFault[] }) {
  const { t } = useTranslation();
  const detail = useDetailOf()(condition);
  return (
    <VStack gap={1}>
      {detail && <Text type="supporting" color="secondary">{detail}</Text>}
      {condition.kind === 'AllowedGroups' && <GroupNames condition={condition} />}
      {condition.memberId && <PersonName id={condition.memberId} />}
      {condition.keepDays && <Text type="supporting" color="secondary">{t('fieldRules.keptFor', { count: condition.keepDays })}</Text>}
      {faults.map((fault) => (
        <Banner key={`${fault.kind}${fault.field ?? ''}${fault.categoryId ?? ''}`} status="error" container="card" title={faultText(t, fault)} />
      ))}
    </VStack>
  );
}

const NO_FAULTS: readonly FieldRuleFault[] = [];

interface Props {
  stage: FieldStage;
  conditions: readonly FieldCondition[];
  faults?: readonly FieldRuleFault[];
  /** What can be done with a condition. A published version has nothing. */
  actionsOf?: (condition: FieldCondition) => { label: string; onClick: () => void }[];
}

/** The conditions of one stage. */
export function ConditionList({ stage, conditions, faults = NO_FAULTS, actionsOf }: Props) {
  const { t } = useTranslation();
  const shown = conditions.filter((condition) => condition.stage === stage);
  if (shown.length === 0) {
    return <Text color="secondary">{t('fieldRules.empty')}</Text>;
  }

  return (
    <List aria-label={t(`fieldRules.stage.${stage}`)} hasDividers>
      {shown.map((condition) => {
        const name = t(`fieldRules.kind.${condition.kind}`);
        return (
          <ListItem
            key={condition.id}
            label={name}
            description={<Description condition={condition} faults={faults.filter(({ conditionId }) => conditionId === condition.id)} />}
            {...(actionsOf && { endContent: <MoreMenu label={t('people.actionsFor', { name })} items={actionsOf(condition)} /> })}
          />
        );
      })}
    </List>
  );
}
