import { Banner } from '@astryxdesign/core/Banner';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useMutation } from '@tanstack/react-query';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { LOCALES } from '../../i18n';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { AssetPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { REPORT_FORMATS } from '../reportCatalogue/result';
import { useChosenAsset } from '../reportCatalogue/useChosenAsset';
import { useAllTeams } from '../teams/teams';
import { minuteOf, timeOf } from '../workOrders/repetition';
import { joined, parted } from '../workforce/choices';
import { nameOfWeekday, WEEKDAY_NUMBERS } from '../workforce/weekdays';
import {
  FORMAT_NAMES, LAST_DAY_OF_MONTH, MOST_RECIPIENTS, readSchedule, REPORT_FREQUENCIES, useRecipients, useSendSchedule, type ReportScheduleItem,
} from './schedules';

const BAD_REQUEST = 400;
const USUAL_MINUTE = 420;
const FIRST_DAY = '1';
const MONTH_DAYS = Array.from({ length: LAST_DAY_OF_MONTH }, (_, index) => String(index + 1));
/** The value of the choice that leaves the language to each recipient. The server takes null for it. */
const OF_EACH_RECIPIENT = '';
const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;
const refused = (name: string, code: string) => new ApiError(BAD_REQUEST, 'validation.failed', { [name]: [code] });

interface Props {
  /** The plan that is changed, or null for a new one. */
  schedule: ReportScheduleItem | null;
  reports: readonly ReportItem[];
  onClose: () => void;
}

/** Plans the delivery of a report. Saving a plan that does not run starts it again. */
export function ScheduleDialog({ schedule, reports, onClose }: Props) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const id = useId();
  const account = useSignedIn();
  const send = useSendSchedule();
  const { data: tree, error: treeError } = useLocationTree();
  const [draft] = useState(() => crypto.randomUUID());
  const [version, setVersion] = useState(schedule?.version ?? 0);
  const isTimeWrong = useRef(false);
  const isDayWrong = useRef(false);
  const find = (reportId: string) => reports.find((report) => report.id === reportId);
  const daily = schedule?.frequency === 'Daily';
  const day = schedule && !daily ? String(schedule.day ?? FIRST_DAY) : FIRST_DAY;
  const form = useForm({
    initial: {
      name: schedule?.name ?? '',
      reportId: schedule?.reportId ?? '',
      site: schedule?.filter.facilityId ?? '',
      team: schedule?.filter.teamId ?? '',
      asset: schedule?.filter.assetId ?? '',
      format: schedule?.format ?? 'Pdf',
      language: schedule?.language ?? OF_EACH_RECIPIENT,
      frequency: schedule?.frequency ?? 'Weekly',
      weekday: schedule?.frequency === 'Weekly' ? day : FIRST_DAY,
      monthDay: schedule?.frequency === 'Monthly' ? day : FIRST_DAY,
      minute: timeOf(schedule?.minute ?? USUAL_MINUTE),
      facilityId: schedule?.facilityId ?? '',
      recipientIds: joined(schedule?.recipients.map((recipient) => recipient.id) ?? []),
      validUntil: schedule?.validUntil ?? '',
    },
    required: ['name', 'reportId', 'frequency', 'minute', 'facilityId', 'recipientIds', 'format', 'validUntil'],
    submit: async (values) => {
      const report = find(values.reportId);
      const minute = minuteOf(values.minute);
      const frequency = oneOf(REPORT_FREQUENCIES, values.frequency);
      const format = oneOf(REPORT_FORMATS, values.format);
      if (!report || !frequency || !format) {
        return;
      }

      if (minute === null || isTimeWrong.current) {
        throw refused('minute', 'invalid');
      }

      if (isDayWrong.current) {
        throw refused('validUntil', 'invalid');
      }

      if (chosen.length === 0) {
        throw refused('recipientIds', 'required');
      }

      if (chosen.length > MOST_RECIPIENTS) {
        throw refused('recipientIds', 'invalid');
      }

      const plan = {
        name: values.name.trim(),
        reportId: report.id,
        facilityId: values.facilityId,
        filter: {
          ...(values.site && { facilityId: values.site }),
          ...(report.hasTeam && values.team && { teamId: values.team }),
          ...(report.hasAsset && values.asset && { assetId: values.asset }),
        },
        format,
        language: values.language === OF_EACH_RECIPIENT ? null : values.language,
        frequency,
        day: frequency === 'Daily' ? null : Number(frequency === 'Weekly' ? values.weekday : values.monthDay),
        minute,
        recipientIds: chosen,
        validUntil: values.validUntil,
      };
      await send(['report-schedule', orgId, schedule?.id ?? draft, version, plan], (headers) => (schedule
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/report-schedules/{id}', {
          params: { path: { orgId, id: schedule.id } }, headers, body: { version, plan },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/report-schedules', { params: { path: { orgId } }, headers, body: plan }))));
      onClose();
    },
  });
  // Another tab saved first: the entries stay, and the next saving counts for the version that is there now.
  const catchUp = useMutation({
    mutationFn: () => readSchedule(orgId, schedule?.id ?? ''),
    onSuccess: (current) => {
      setVersion(current.version);
      form.reset();
    },
  });
  const { values, field } = form;
  const report = find(values.reportId);
  const { data: people, error: peopleError, isLoading: isLoadingPeople } = useRecipients(values.reportId, values.site);
  const canSeeTeams = Boolean(report?.hasTeam) && isAllowedSomewhere(account, 'ViewTeams');
  const canSeeAssets = Boolean(report?.hasAsset) && isAllowedSomewhere(account, 'ViewAssets');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const asset = useChosenAsset(canSeeAssets && values.asset ? values.asset : null);
  const sites = (tree ?? []).filter((item) => item.kind === 'Facility' && isAllowedIn(account, 'ViewReports', item.id));
  const zone = sites.find((item) => item.id === values.facilityId)?.timeZone ?? account.organization.timeZone;
  const options = (people ?? []).map(({ id: value, name }) => ({ value, label: name }));
  // Who was chosen earlier and may not open the report stays visible, so that the person can take them out.
  const closed = people
    ? (schedule?.recipients ?? []).filter((one) => !options.some(({ value }) => value === one.id)).map((one) => ({
      value: one.id, label: t('reportSchedules.withoutRight', { name: one.name ?? t('reportSchedules.unknownPerson') }),
    }))
    : [];
  const known = [...options, ...closed];
  // With another report or site a person can leave the list. They are not sent unseen.
  const chosen = parted(values.recipientIds).filter((one) => !people || known.some(({ value }) => value === one));
  const { value: _recipients, onChange: changeRecipients, htmlName: _name, ...recipients } = field('recipientIds');
  const { value: time, onChange: changeTime, htmlName: _minute, ...minute } = field('minute');
  const clearable = (name: 'site' | 'team') => ({
    ...field(name), value: values[name] || null, onChange: (value: string | null) => form.set(name, value ?? ''), hasClear: true as const,
  });
  const site = clearable('site');
  const frequency = oneOf(REPORT_FREQUENCIES, values.frequency) ?? 'Weekly';
  const isRestart = schedule !== null && schedule.state !== 'Active';
  return (
    <EditDialog
      title={t(schedule ? (isRestart ? 'reportSchedules.restart' : 'reportSchedules.change') : 'reportSchedules.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending || catchUp.isPending}
      {...(isRestart && { saveLabel: t('reportSchedules.start') })}
      form={id}
      onReload={() => catchUp.mutate()}
      isKept
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={catchUp.error} />
      <ProblemBanner error={treeError ?? teamsError} />
      {catchUp.isSuccess && <Banner role="status" status="info" container="card" title={t('reportSchedules.caughtUp')} />}
      <form id={id} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...field('name')} label={t('locations.name')} />
          <Selector
            {...field('reportId')}
            label={t('reportResult.report')}
            placeholder={t('common.choose')}
            options={reports.filter((one) => !one.obstacle || one.id === schedule?.reportId).map((one) => ({ value: one.id, label: one.name }))}
            hasSearch
          />
          {report && <Text type="supporting" color="secondary">{report.description}</Text>}
          <Selector
            {...site}
            label={t('members.site')}
            placeholder={t('members.anySite')}
            options={sites.map((item) => namedOption(t, item))}
            onChange={(value: string | null) => {
              site.onChange(value);
              // An asset belongs to one site.
              form.set('asset', '');
            }}
            hasSearch
          />
          {canSeeTeams && (
            <Selector
              {...clearable('team')}
              label={t('approvals.team')}
              placeholder={t('workOrders.anyTeam')}
              options={(teams ?? []).map(({ id: value, name }) => ({ value, label: name }))}
              hasSearch
            />
          )}
          {canSeeAssets && values.site && (
            <AssetPicker
              label={t('requests.asset')}
              placeholder={t('reportResult.anyAsset')}
              site={values.site}
              value={asset}
              onChange={(next) => form.set('asset', next?.id ?? '')}
              status={undefined}
            />
          )}
          <Selector
            {...field('frequency')}
            label={t('reportSchedules.frequency')}
            {...(report && { description: t(`reportSchedules.${report.looksAhead ? 'ahead' : 'back'}.${frequency}`) })}
            options={REPORT_FREQUENCIES.map((value) => ({ value, label: t(`reportSchedules.frequencies.${value}`) }))}
          />
          {frequency === 'Weekly' && (
            <Selector
              {...field('weekday')}
              label={t('reportSchedules.weekday')}
              options={WEEKDAY_NUMBERS.map((value) => ({ value: String(value), label: nameOfWeekday(value, i18n.language) }))}
            />
          )}
          {frequency === 'Monthly' && (
            <Selector
              {...field('monthDay')}
              label={t('reportSchedules.monthDay')}
              description={t('reportSchedules.monthDayHelp')}
              options={MONTH_DAYS.map((value) => ({ value, label: value }))}
            />
          )}
          <Selector
            {...field('facilityId')}
            label={t('reportSchedules.clock')}
            placeholder={t('common.choose')}
            description={values.facilityId ? t('reportSchedules.zone', { zone }) : t('reportSchedules.clockHelp')}
            options={sites.map((item) => namedOption(t, item))}
            hasSearch
          />
          <TimeInput
            {...minute}
            label={t('reportSchedules.time')}
            value={isTime(time) ? time : undefined}
            onChange={(next) => changeTime(next ?? '')}
            onEntryErrorChange={(error) => {
              isTimeWrong.current = error !== null;
            }}
          />
          <ProblemBanner error={peopleError} texts={{ 'auth.forbidden': t('reportSchedules.siteClosed') }} />
          {values.reportId && (
            <MultiSelector
              {...recipients}
              label={t('reportSchedules.recipients')}
              description={t('reportSchedules.recipientsHelp', { most: MOST_RECIPIENTS })}
              placeholder={t('common.choose')}
              options={known}
              value={chosen}
              onChange={(next) => changeRecipients(joined(next))}
              triggerDisplay="labels"
              hasSearch
              isLoading={isLoadingPeople}
            />
          )}
          <Selector
            {...field('format')}
            label={t('reportSchedules.format')}
            options={REPORT_FORMATS.map((value) => ({ value, label: FORMAT_NAMES[value] }))}
          />
          <Selector
            {...field('language')}
            label={t('reportSchedules.language')}
            description={t(values.language === OF_EACH_RECIPIENT ? 'reportSchedules.languageHelp' : 'reportSchedules.languageFixedHelp')}
            options={[
              { value: OF_EACH_RECIPIENT, label: t('reportSchedules.languageOfEach') },
              ...LOCALES.map((value) => ({ value, label: t(`language.${value}`) })),
            ]}
          />
          <DayInput
            label={t('reportSchedules.validUntil')}
            description={t('reportSchedules.validUntilHelp')}
            input={field('validUntil')}
            onEntryErrorChange={(error) => {
              isDayWrong.current = error !== null;
            }}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
