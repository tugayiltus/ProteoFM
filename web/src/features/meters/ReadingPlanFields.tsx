import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { Form } from '../../shell/useForm';
import type { Entry } from '../assets/assets';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { NumberField, TeamPicker, TimeField } from './MeterInputs';
import type { MeterFields } from './useMeterFields';

type Name = 'intervalDays' | 'nextReadingAt' | 'readingTitle' | 'readingWorkTypeId' | 'readingTeamId';

interface Props {
  /** The team belongs to a site, so without one there is nothing to choose from. */
  site: string;
  form: Pick<Form<Name>, 'field' | 'set'>;
  fields: MeterFields;
  type: Entry | null;
  onType: (type: Entry | null) => void;
  team: Entry | null;
  onTeam: (team: Entry | null) => void;
}

/** How often something is read, and which work asks for a reading that is late. */
export function ReadingPlanFields({ site, form, fields, type, onType, team, onTeam }: Props) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('meters.readings')} help={t('meters.readingsHelp')}>
      <NumberField
        name="intervalDays"
        label={t('meters.interval')}
        units={t('join.days')}
        field={form.field('intervalDays')}
        fields={fields}
        isInteger
      />
      <TimeField
        name="nextReadingAt"
        label={t('meters.next')}
        description={t('workOrders.dueHelp', { zone: fields.timeZone })}
        field={form.field('nextReadingAt')}
        fields={fields}
      />
      <TextInput {...form.field('readingTitle')} label={t('meters.readingTitle')} />
      <WorkTypePicker
        value={type}
        onChange={(next) => {
          onType(next);
          form.set('readingWorkTypeId', next?.id ?? '');
        }}
        status={form.field('readingWorkTypeId').status}
      />
      {site && (
        <TeamPicker
          site={site}
          value={team}
          onChange={(next) => {
            onTeam(next);
            form.set('readingTeamId', next?.id ?? '');
          }}
          status={form.field('readingTeamId').status}
        />
      )}
    </SettingsGroup>
  );
}
