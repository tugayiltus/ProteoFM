import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { fullName, useAllDepartments } from '../departments/departments';
import { PeoplePicker } from '../members/PeoplePicker';
import { useMemberName } from '../members/members';
import { AssetChoice } from '../procedures/AssetChoice';
import { useAllTeams } from '../teams/teams';
import { typeName, useAllRequestCategories, useAllWorkTypes } from '../workCatalog/workCatalog';
import { SOURCES, type WorkFilter } from './workFilter';
import { STAGES } from './workOrders';

interface Props { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }

function Choices({ address, filter }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams } = useAllTeams(canSeeTeams);
  const { data: types, error: typesError } = useAllWorkTypes(true);
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const { data: departments, error: departmentsError } = useAllDepartments(canSeeTeams);
  const person = useMemberName(filter.person);
  const named = (records: { id: string; name: string }[] | undefined) => (records ?? []).map(({ id, name }) => ({ value: id, label: name }));
  const choices: { name: 'team' | 'stage' | 'source' | 'type' | 'category' | 'department'; label: string; any: string; options: { value: string; label: string }[] }[] = [
    ...(canSeeTeams ? [{ name: 'team' as const, label: t('approvals.team'), any: t('workOrders.anyTeam'), options: named(teams) }] : []),
    { name: 'stage', label: t('workStage.title'), any: t('workStage.any'), options: STAGES.map((value) => ({ value, label: t(`workStage.${value}`) })) },
    { name: 'source', label: t('workSource.title'), any: t('workSource.any'), options: SOURCES.map((value) => ({ value, label: t(`workSource.${value}`) })) },
    {
      name: 'type', label: t('approvals.workType'), any: t('workOrders.anyType'),
      options: (types ?? []).map((type) => ({ value: type.id, label: typeName(t, type) })),
    },
    { name: 'category', label: t('requests.category'), any: t('workOrders.anyCategory'), options: named(categories) },
    ...(canSeeTeams ? [{
      name: 'department' as const, label: t('departments.department'), any: t('workOrders.anyDepartment'),
      options: named(departments?.map(({ id, path, name }) => ({ id, name: fullName(path, name) }))),
    }] : []),
  ];
  const day = (name: 'dueFrom' | 'dueUntil') => (
    { value: filter[name] ?? '', onChange: (next: string) => address.change(name, next), isRequired: false }
  );
  return (
    <VStack gap={3}>
      <ProblemBanner error={typesError ?? categoriesError ?? departmentsError} />
      <HStack gap={3} wrap="wrap" vAlign="end">
        {choices.map(({ name, label, any, options }) => (
          <Selector
            key={name}
            label={label}
            value={filter[name]}
            placeholder={any}
            options={options}
            onChange={(value) => address.change(name, value)}
            hasClear
            hasSearch
          />
        ))}
        {isAllowedSomewhere(account, 'ViewAssets') && (
          <AssetChoice value={filter.asset} placeholder={t('workOrders.anyAsset')} onChange={(id) => address.choose('asset', id)} />
        )}
        <DayInput label={t('workOrders.dueFrom')} input={day('dueFrom')} />
        <DayInput label={t('workOrders.dueUntil')} input={day('dueUntil')} />
      </HStack>
      {isAllowed(account, 'ViewMembers') && (
        <PeoplePicker
          label={t('workOrders.responsible')}
          chosen={filter.person ? [{ id: filter.person, name: person ?? t('procedures.contents.unknownPerson'), isActive: true }] : []}
          onChange={([next]) => address.change('person', next?.id ?? null)}
          isSingle
        />
      )}
    </VStack>
  );
}

const FOLDED = ['team', 'stage', 'source', 'type', 'category', 'department', 'asset', 'dueFrom', 'dueUntil', 'person'] as const;

/** The filters that a person needs less often. Their lists are read when somebody opens them. The button counts those that are set. */
export function MoreFilters(props: Props) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const number = FOLDED.filter((name) => props.filter[name] !== null).length;
  return (
    <Collapsible
      trigger={number > 0 ? t('workOrders.moreFiltersSet', { number }) : t('workOrders.moreFilters')}
      isOpen={isOpen}
      onOpenChange={setIsOpen}
    >
      {isOpen && <Choices {...props} />}
    </Collapsible>
  );
}
