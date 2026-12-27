import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { isClockTime } from '../../shell/zonedTime';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import type { MeterFields } from './useMeterFields';

type Field = ReturnType<Form<string>['field']>;
interface Props { name: string; label: string; description?: string; field: Field; fields: MeterFields }

/** Without limits here: the field would change a number out of range by itself, and the server says what is allowed. */
export function NumberField({ name, label, description, field, fields, units, isInteger = false }: Props & { units?: string; isInteger?: boolean }) {
  const { value, onChange, ...rest } = field;
  return (
    <NumberInput
      {...rest}
      label={label}
      {...(description && { description })}
      {...(units && { units })}
      value={value === '' ? null : Number(value)}
      onChange={(next: number | null | undefined) => onChange(next?.toString() ?? '')}
      onEntryErrorChange={fields.watch(name)}
      isIntegerOnly={isInteger}
      hasClear
    />
  );
}

/** A date with a time, as the clocks of the person show it. */
export function TimeField({ name, label, description, field, fields }: Props) {
  const { value, htmlName: _name, onChange, ...status } = field;
  return (
    <DateTimeInput
      label={label}
      {...(description && { description })}
      value={isClockTime(value) ? value : undefined}
      onChange={(next) => onChange(next ?? '')}
      onEntryErrorChange={fields.watch(name)}
      {...status}
    />
  );
}

/** The team of the site that gets the work. */
export function TeamPicker({ site, value, onChange, status }: {
  site: string; value: Entry | null; onChange: (next: Entry | null) => void; status: Field['status'];
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, site]);
  return (
    <RecordPicker
      label={t('approvals.team')}
      placeholder={t('approvals.findTeam')}
      none={t('teams.none')}
      find={find}
      value={value}
      onChange={onChange}
      status={status}
      isRequired
    />
  );
}
