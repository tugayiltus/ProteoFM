import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useTranslation } from 'react-i18next';
import { isFieldError } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { SiteFilter } from '../reports/SiteFilter';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { minuteOf } from '../workOrders/repetition';
import { useStatusName } from '../workOrders/useStatusName';
import { QueueFilters } from '../workforce/QueueFilters';
import { MoreOperationFilters } from './MoreOperationFilters';
import { dayChange, OPERATION_STATUSES, questionOf, refusalsOf, type Address } from './filter';
import type { OperationViewItem } from './operationViews';

const REPORT_RIGHTS = ['ViewReports'] as const;
/** The longest period that the server reads. */
const LONGEST_PERIOD = 366;

const isTime = (text: string | null): text is NonNullable<TimeInputProps['value']> => text !== null && minuteOf(text) !== null;

/** Only what the view takes. The choice stands in the address, so a link and a reload open the same numbers. */
export function OperationFilters({ view, address, error }: { view: OperationViewItem; address: Address; error: unknown }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const question = questionOf(address, view);
  const refusals = refusalsOf(error);
  const refused = (name: string) => {
    const code = refusals[name]?.[0];
    return code === undefined ? undefined : { type: 'error' as const, message: t(`fieldError.${isFieldError(code) ? code : 'invalid'}`) };
  };
  const day = (name: 'from' | 'to') => {
    const status = refused(name);
    return {
      value: question[name] ?? '',
      onChange: (next: string) => address.changeAll(dayChange(question, name, next || null)),
      isRequired: false,
      ...(status && { status }),
    };
  };
  const time = (name: 'fromTime' | 'toTime', ofDay: string | null) => {
    const status = refused(name);
    return {
      value: isTime(question[name]) ? question[name] : undefined,
      onChange: (next: string | undefined) => address.change(name, next ?? null),
      isDisabled: ofDay === null,
      disabledMessage: t('operationViews.dayFirst'),
      hasClear: true,
      ...(status && { status }),
    };
  };
  const status = refused('status');
  const priorityStatus = refused('priority');
  // A shift belongs to its site, so another site takes it away.
  const siteAddress = { ...address, change: (name: string, value: string | null) => address.changeAll({ [name]: value, shift: null }) };
  return (
    <VStack gap={2}>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <DayInput label={t('period.from')} input={day('from')} />
        <TimeInput label={t('operationViews.fromTime')} {...time('fromTime', question.from)} />
        <DayInput label={t('period.to')} input={day('to')} />
        <TimeInput label={t('operationViews.toTime')} {...time('toTime', question.to)} />
        <SiteFilter address={siteAddress} rights={REPORT_RIGHTS} />
        {view.filters.includes('Status') && (
          <Selector
            label={t('requests.status')}
            value={question.status}
            placeholder={t('workOrders.anyStatus')}
            options={OPERATION_STATUSES.map((value) => ({ value, label: statusName(value) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
            {...(status && { status })}
          />
        )}
        {view.filters.includes('Priority') && (
          <Selector
            label={t('requestCategories.priority')}
            value={question.priority}
            placeholder={t('operationViews.anyPriority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
            onChange={(value) => address.change('priority', value)}
            hasClear
            {...(priorityStatus && { status: priorityStatus })}
          />
        )}
        <QueueFilters address={address} fields={view.filters} />
      </HStack>
      <Text type="supporting" color="secondary">{t('operationViews.hours', { count: LONGEST_PERIOD })}</Text>
      <MoreOperationFilters view={view} address={address} question={question} refused={refused} />
      {view.canSplitByPerson && (
        <Switch
          label={t('operationViews.byPerson')}
          description={t('operationViews.byPersonHelp')}
          value={question.byPerson === true}
          onChange={(value) => address.change('byPerson', value ? 'true' : null)}
        />
      )}
    </VStack>
  );
}
