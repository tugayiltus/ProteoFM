import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { writeDay } from '../../shell/dateText';
import { preferencesKey, usePreferences, type DateFormat, type Preferences, type WeekStart } from '../../shell/usePreferences';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { weekdayName } from '../calendars/calendars';

const DATE_FORMATS = ['Language', 'DayMonthYear', 'MonthDayYear', 'YearMonthDay'] as const satisfies readonly DateFormat[];
const WEEK_STARTS = ['Language', 'Monday', 'Saturday', 'Sunday'] as const satisfies readonly WeekStart[];
/** The last day of a year shows which number is the day and which one is the month. */
const EXAMPLE = '2026-12-31';

/** How the person sees dates in this organization. A choice is saved at once. It moves no date and no due time. */
export function ViewGroup() {
  const { t, i18n } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  const { data, error } = usePreferences();
  const save = useMutation({
    // The server takes both choices together, so a second change waits for the first one.
    scope: { id: 'user-preferences' },
    mutationFn: (body: Preferences) => unwrap(api.PUT('/api/v1/orgs/{orgId}/user-preferences', { params: { path: { orgId } }, body })),
    onSuccess: (saved) => client.setQueryData(preferencesKey(orgId), saved),
  });
  const shown = save.isPending ? save.variables : data;
  return (
    <SettingsGroup title={t('profile.view')} help={t('profile.viewHelp')}>
      <ProblemBanner error={error ?? save.error} />
      {save.isSuccess && <Done text={t('profile.viewSaved')} />}
      {!shown && !error && <Spinner label={t('common.loading')} />}
      {shown && (
        <>
          <Selector
            label={t('profile.dateFormat')}
            value={shown.dateFormat}
            options={DATE_FORMATS.map((value) => ({
              value, label: value === 'Language' ? t('profile.asLanguage') : t(`profile.dateFormats.${value}`, { example: writeDay(EXAMPLE, value, i18n.language) }),
            }))}
            onChange={(value) => save.mutate({ ...shown, dateFormat: oneOf(DATE_FORMATS, value) ?? shown.dateFormat })}
          />
          <Selector
            label={t('profile.weekStart')}
            value={shown.weekStart}
            options={WEEK_STARTS.map((value) => ({
              value, label: value === 'Language' ? t('profile.asLanguage') : weekdayName(value, i18n.language),
            }))}
            onChange={(value) => save.mutate({ ...shown, weekStart: oneOf(WEEK_STARTS, value) ?? shown.weekStart })}
          />
        </>
      )}
    </SettingsGroup>
  );
}
