import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { TargetChoice } from './TargetChoice';
import { handoverFields, type EscalationTarget } from './handoverValues';
import { useTargetName } from './useTargetName';

/** The team or the person that a level hands the work over to. */
export function HandoverChoice({ number, form, facilityId }: { number: number; form: Form<string>; facilityId: string | null }) {
  const { t } = useTranslation();
  return (
    <TargetChoice
      fields={handoverFields(number)}
      labels={{
        kind: t('escalations.handover', { number }),
        nobody: t('escalations.handoverNobody'),
        team: t('escalations.teamOf', { number }),
        person: t('escalations.personOf', { number }),
      }}
      form={form}
      facilityId={facilityId}
    />
  );
}

/** Says in the list to whom a level hands the work over. */
export function HandoverText({ number, target }: { number: number; target: EscalationTarget }) {
  const { t } = useTranslation();
  const name = useTargetName(target);
  return <Text>{t('escalations.handedTo', { number, name })}</Text>;
}
