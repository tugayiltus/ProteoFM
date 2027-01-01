import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { AbsencesDialog } from './AbsencesDialog';
import { PersonDialog } from './PersonDialog';
import { QualificationsDialog } from './QualificationsDialog';
import { useTypeOptions } from './useTypeOptions';
import { useAllSkills, usePeopleOfSite, type PlannedSite, type WorkforcePerson } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type Row = WorkforcePerson & Record<string, unknown>;

/** Everybody who can do work in the site: what they can do, what they take, and when they are away. */
export function PeopleTab({ site, address }: { site: PlannedSite & { timeZone: string }; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = usePeopleOfSite(site.id, useDebounced(address.search), address.page);
  const { data: skills, error: skillsError } = useAllSkills();
  const { nameOf, error: typesError } = useTypeOptions();
  const [open, setOpen] = useState<{ what: 'profile' | 'absences' | 'qualifications'; person: WorkforcePerson } | null>(null);
  const close = () => setOpen(null);
  const skillNames = (ids: readonly string[]) => (skills ?? []).filter(({ id }) => ids.includes(id)).map(({ name }) => name).join(', ');
  // The list behind the dialog is read again after each absence, and the dialog shows what is true now.
  const shown = open && (data?.items.find(({ id }) => id === open.person.id) ?? open.person);
  return (
    <>
      <ProblemBanner error={skillsError ?? typesError} />
      <ListFrame address={address} searchLabel={t('people.search')} none={t('workforce.nobody')} error={error} data={data}>
        <RecordTable<Row>
          aria-label={t('workforce.people')}
          data={data?.items ?? []}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'name', header: t('members.person'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name }) => <Text weight="semibold">{name}</Text>,
            },
            {
              key: 'skillIds', header: t('workforce.skills'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ skillIds }) => <Text>{skillIds.length > 0 ? skillNames(skillIds) : t('workforce.noSkill')}</Text>,
            },
            {
              key: 'workTypeIds', header: t('workTypes.title'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ workTypeIds }) => <Text>{workTypeIds.length > 0 ? workTypeIds.map(nameOf).join(', ') : t('workforce.everyType')}</Text>,
            },
            {
              key: 'absences', header: t('workforce.absences'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ absences }) => (
                <VStack gap={1}>
                  {absences.length === 0 && <Text color="secondary">{t('workforce.noAbsence')}</Text>}
                  {absences.map(({ id, startsAt, endsAt, isOutside }) => (
                    <Text key={id}>
                      {t(isOutside ? 'workforce.outside.fromTo' : 'workforce.fromTo', { from: dateTimeIn(site.timeZone, startsAt), to: dateTimeIn(site.timeZone, endsAt) })}
                    </Text>
                  ))}
                </VStack>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (person) => (
                <MoreMenu
                  label={t('people.actionsFor', { name: person.name })}
                  items={[
                    { label: t('workforce.profile'), onClick: () => setOpen({ what: 'profile', person }) },
                    { label: t('workforce.qualifications'), onClick: () => setOpen({ what: 'qualifications', person }) },
                    { label: t('workforce.absences'), onClick: () => setOpen({ what: 'absences', person }) },
                  ]}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {open?.what === 'profile' && <PersonDialog person={open.person} onClose={close} />}
      {open?.what === 'qualifications' && <QualificationsDialog person={open.person} timeZone={site.timeZone} onClose={close} />}
      {open?.what === 'absences' && shown && <AbsencesDialog person={shown} timeZone={site.timeZone} onClose={close} />}
    </>
  );
}
