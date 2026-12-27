import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { useMemberName } from '../members/members';
import { useAllTeams } from '../teams/teams';
import { handoverFields, PERSON, TEAM, type EscalationTarget } from './handoverValues';

/** The team or the person that a level hands the work over to. Only one of the two is possible. */
export function HandoverChoice({ number, form, facilityId }: { number: number; form: Form<string>; facilityId: string | null }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canSeeTeams = isAllowed(account, 'ViewTeams');
  const canSeePeople = isAllowed(account, 'ViewMembers');
  const fields = handoverFields(number);
  const kind = form.values[fields.kind];
  const personId = form.values[fields.person] ?? '';
  const { data: teams } = useAllTeams(canSeeTeams && kind === TEAM);
  /** The person as it was chosen here. The rules hold only the id. */
  const [chosen, setChosen] = useState<PersonItem | null>(null);
  const known = useMemberName(chosen?.id === personId || !personId ? null : personId);
  const person = chosen?.id === personId ? chosen : { id: personId, name: known ?? t('escalations.unknownTarget'), isActive: true };
  const { status: personStatus } = form.field(fields.person);
  return (
    <VStack gap={2}>
      <Selector
        label={t('escalations.handover', { number })}
        value={kind || null}
        placeholder={t('escalations.handoverNobody')}
        options={[
          ...(canSeeTeams || kind === TEAM ? [{ value: TEAM, label: t('escalations.handoverTeam') }] : []),
          ...(canSeePeople || kind === PERSON ? [{ value: PERSON, label: t('escalations.handoverPerson') }] : []),
        ]}
        onChange={(value) => form.set(fields.kind, value ?? '')}
        hasClear
      />
      {kind === TEAM && canSeeTeams && (
        <Selector
          {...form.field(fields.team)}
          label={t('escalations.teamOf', { number })}
          options={(teams ?? [])
            .filter((team) => team.isActive && (facilityId === null || team.facilityId === facilityId))
            .map(({ id, name }) => ({ value: id, label: name }))}
          isRequired
          hasSearch
        />
      )}
      {kind === PERSON && canSeePeople && (
        <PeoplePicker
          label={t('escalations.personOf', { number })}
          chosen={personId ? [person] : []}
          onChange={([next]) => {
            setChosen(next ?? null);
            form.set(fields.person, next?.id ?? '');
          }}
          isSingle
          {...(facilityId && { worksIn: facilityId })}
          {...(personStatus && { status: personStatus })}
        />
      )}
    </VStack>
  );
}

/** Says in the list to whom a level hands the work over. */
export function HandoverText({ number, target }: { number: number; target: EscalationTarget }) {
  const { t } = useTranslation();
  const canSeeTeams = isAllowed(useSignedIn(), 'ViewTeams');
  const { data: teams } = useAllTeams(canSeeTeams && target.teamId !== null);
  const person = useMemberName(target.assigneeId);
  const name = teams?.find(({ id }) => id === target.teamId)?.name ?? person ?? t('escalations.unknownTarget');
  return <Text>{t('escalations.handedTo', { number, name })}</Text>;
}
