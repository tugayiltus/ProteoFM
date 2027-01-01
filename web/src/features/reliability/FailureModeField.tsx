import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { useActiveFailureModes, type DowntimeValues } from './reliability';

interface Props {
  input: ReturnType<Form<string>['field']>;
  /** What the downtime has already. It stays a choice when it is not active any more. */
  present: DowntimeValues['failureMode'];
  /** Whether the record needs it. A downtime can be recorded before anybody knows it. */
  isRequired?: boolean;
}

/** How the asset broke, chosen from the list of the organization. */
export function FailureModeField({ input: { value, onChange, ...input }, present, isRequired = false }: Props) {
  const { t } = useTranslation();
  const { data, error } = useActiveFailureModes();
  const active = data ?? [];
  const modes = present && !active.some(({ id }) => id === present.id) ? [present, ...active] : active;
  return (
    <>
      <ProblemBanner error={error} />
      {isRequired && data?.length === 0 && <Text>{t('failureModes.noneYet')}</Text>}
      <Selector
        {...input}
        label={t('failureModes.mode')}
        placeholder={t(isRequired ? 'common.choose' : 'reliability.unknown')}
        value={value || null}
        options={modes.map(({ id, name }) => ({ value: id, label: name }))}
        onChange={(next) => onChange(next ?? '')}
        hasClear
        hasSearch
      />
    </>
  );
}
