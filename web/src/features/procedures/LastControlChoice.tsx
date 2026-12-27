import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { Entry } from '../assets/assets';
import { ProcedurePicker } from './ProcedurePicker';
import { procedureLabel, useProcedure } from './procedures';

/** The form with which another person looks at the finished work. The draft knows only its id, so the name is read. */
export function LastControlChoice({ value, onChange }: { value: string | null; onChange: (id: string | null) => void }) {
  const { t } = useTranslation();
  const [chosen, setChosen] = useState<Entry | null>(null);
  const isKnown = value === null || chosen?.id === value;
  const { data, error } = useProcedure(value ?? '', !isKnown);
  const entryOf = (id: string): Entry => {
    if (chosen?.id === id) {
      return chosen;
    }

    // Without its name the choice is still there. An empty field would say that no control is asked for.
    return { id, label: data ? procedureLabel(data) : t(error ? 'procedures.lastControl.unknown' : 'common.loading') };
  };
  return (
    <SettingsGroup title={t('procedures.lastControl.title')} help={t('procedures.lastControl.help')}>
      <ProblemBanner error={isKnown ? null : error} />
      <ProcedurePicker<Entry>
        label={t('procedures.lastControl.form')}
        value={value === null ? null : entryOf(value)}
        onChange={(entry) => {
          setChosen(entry);
          onChange(entry?.id ?? null);
        }}
        status={undefined}
      />
    </SettingsGroup>
  );
}
