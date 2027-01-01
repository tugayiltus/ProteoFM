import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isPassing } from '../../api/queries';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { AssetPicker } from '../assets/RecordPicker';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { NumberField } from '../meters/MeterInputs';
import { useMeterFields } from '../meters/useMeterFields';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { useChosenAsset } from '../reportCatalogue/useChosenAsset';
import { useAllTeams } from '../teams/teams';
import type { DashboardCard } from './dashboards';
import {
  CARD_MEASURES, COLORS, dimensionsOf, LONGEST_REFRESH, LONGEST_TITLE, needsDimension, shapesOf, SIZES,
} from './draft';

const BAD_REQUEST = 400;
const YES = 'yes';
const TIMES = ['Usual', 'Days', 'Fixed'] as const;
const NUMBERS = ['days', 'target', 'refreshMinutes'] as const;
const ENTRIES = [...NUMBERS, 'from', 'to'] as const;
const FIRST_SIZE = 'Medium';

const textOf = (value: number | null | undefined) => value?.toString() ?? '';
const numberOf = (text: string) => (text === '' ? null : Number(text));
const isBetween = (value: number | null, last: number) => value === null || (Number.isInteger(value) && value >= 1 && value <= last);

function timeOf(card: DashboardCard | null): typeof TIMES[number] {
  if (card?.days) {
    return 'Days';
  }

  return card?.filter.from || card?.filter.to ? 'Fixed' : 'Usual';
}

interface Props {
  /** The card that is changed, or null for a new one. */
  card: DashboardCard | null;
  reports: readonly ReportItem[];
  /** Whether the dashboard behind the dialog has changes that are not saved. */
  isPageUnsaved: boolean;
  onDone: (card: DashboardCard) => void;
  onClose: () => void;
}

/** What a card shows and how. Only what the chosen report offers can be chosen. */
export function CardDialog({ card, reports, isPageUnsaved, onDone, onClose }: Props) {
  const { t } = useTranslation();
  const id = useId();
  const account = useSignedIn();
  const { data: tree, error: treeError } = useLocationTree();
  const fields = useMeterFields();
  const find = (reportId: string) => reports.find((report) => report.id === reportId);
  const shapeOf = (report: ReportItem, shape: string) => oneOf(shapesOf(report), shape) ?? 'Number';
  const form = useForm({
    initial: {
      reportId: card?.reportId ?? '',
      title: card?.title ?? '',
      shape: card?.shape ?? 'Number',
      dimension: card?.dimension ?? '',
      measure: card?.measure ?? 'Value',
      size: card?.size ?? FIRST_SIZE,
      color: card?.color ?? 'Neutral',
      time: timeOf(card),
      days: textOf(card?.days),
      from: card?.filter.from ?? '',
      to: card?.filter.to ?? '',
      site: card?.filter.facilityId ?? '',
      team: card?.filter.teamId ?? '',
      asset: card?.filter.assetId ?? '',
      comparesBefore: card?.comparesBefore ? YES : '',
      target: textOf(card?.target),
      isTargetLimit: card?.isTargetLimit ? YES : '',
      refreshMinutes: textOf(card?.refreshMinutes),
    },
    required: ({ reportId, shape, time }) => {
      const chosen = find(reportId);
      const hasTime = chosen !== undefined && chosen.time !== 'Now';
      return [
        'reportId',
        ...(chosen && needsDimension(shapeOf(chosen, shape)) ? ['dimension' as const] : []),
        ...(hasTime && time === 'Days' ? ['days' as const] : []),
        ...(hasTime && time === 'Fixed' ? ['from' as const, 'to' as const] : []),
      ];
    },
    submit: async (values) => {
      const report = find(values.reportId);
      if (!report) {
        return;
      }

      fields.check(ENTRIES);
      const hasTime = report.time !== 'Now';
      const isFixed = hasTime && values.time === 'Fixed';
      const days = hasTime && values.time === 'Days' ? numberOf(values.days) : null;
      const refreshMinutes = numberOf(values.refreshMinutes);
      const title = values.title.trim();
      const wrong = [
        ...(title.length > LONGEST_TITLE ? ['title'] : []),
        ...(isBetween(days, report.longestRange) ? [] : ['days']),
        ...(isBetween(refreshMinutes, LONGEST_REFRESH) ? [] : ['refreshMinutes']),
        ...(isFixed && values.from > values.to ? ['to'] : []),
      ];
      if (wrong.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(wrong.map((name) => [name, ['invalid']])));
      }

      const shape = shapeOf(report, values.shape);
      const target = numberOf(values.target);
      onDone({
        id: card?.id ?? crypto.randomUUID(),
        reportId: report.id,
        title: title || null,
        shape,
        dimension: oneOf(dimensionsOf(report, shape), values.dimension),
        measure: oneOf(CARD_MEASURES, values.measure) ?? 'Value',
        size: oneOf(SIZES, values.size) ?? FIRST_SIZE,
        color: oneOf(COLORS, values.color) ?? 'Neutral',
        refreshMinutes,
        target,
        isTargetLimit: target !== null && values.isTargetLimit === YES,
        filter: {
          ...(isFixed && { from: values.from, to: values.to }),
          ...(values.site && { facilityId: values.site }),
          ...(report.hasTeam && values.team && { teamId: values.team }),
          ...(report.hasAsset && values.asset && { assetId: values.asset }),
        },
        days,
        comparesBefore: hasTime && values.comparesBefore === YES,
      });
      await Promise.resolve();
    },
  });
  const { values, field } = form;
  const report = find(values.reportId);
  const shape = report && shapeOf(report, values.shape);
  const dimensions = report && shape ? dimensionsOf(report, shape) : [];
  const canSeeTeams = Boolean(report?.hasTeam) && isAllowedSomewhere(account, 'ViewTeams');
  const canSeeAssets = Boolean(report?.hasAsset) && isAllowedSomewhere(account, 'ViewAssets');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const asset = useChosenAsset(canSeeAssets && values.asset ? values.asset : null);
  const sites = (tree ?? []).filter((item) => item.kind === 'Facility' && isAllowedIn(account, 'ViewReports', item.id));
  const clearable = (name: 'dimension' | 'site' | 'team') => ({
    ...field(name), value: values[name] || null, onChange: (value: string | null) => form.set(name, value ?? ''), hasClear: true as const,
  });
  const site = clearable('site');
  const number = (name: typeof NUMBERS[number]) => ({ name, field: field(name), fields });
  return (
    <EditDialog
      title={t(card ? 'dashboards.changeCard' : 'dashboards.addCard')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isPageUnsaved={isPageUnsaved}
      isSaving={form.isPending}
      saveLabel={t(card ? 'dashboards.takeOver' : 'common.add')}
      form={id}
      onReload={onClose}
      onClose={onClose}
    >
      <ProblemBanner error={(isPassing(treeError) ? treeError : null) ?? teamsError} />
      <form id={id} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...field('reportId')}
            label={t('reportResult.report')}
            placeholder={t('common.choose')}
            options={reports.filter((one) => !one.obstacle || one.id === card?.reportId).map((one) => ({ value: one.id, label: one.name }))}
            hasSearch
          />
          {report && shape && (
            <>
              <Text type="supporting" color="secondary">{report.description}</Text>
              <TextInput {...field('title')} label={t('dashboards.cardTitle')} description={t('dashboards.cardTitleHelp')} />
              <Selector
                {...field('shape')}
                value={shape}
                label={t('dashboards.shape')}
                options={shapesOf(report).map((value) => ({ value, label: t(`dashboards.shapes.${value}`) }))}
              />
              {dimensions.length > 0 && (
                <Selector
                  {...clearable('dimension')}
                  value={oneOf(dimensions, values.dimension)}
                  label={t('reportResult.groupBy')}
                  placeholder={needsDimension(shape) ? t('common.choose') : t('reportResult.noGroups')}
                  options={dimensions.map((value) => ({ value, label: t(`reportResult.dimension.${value}`) }))}
                />
              )}
              <Selector
                {...field('measure')}
                label={t('dashboards.measure')}
                options={CARD_MEASURES.map((value) => ({ value, label: t(`reportResult.measure.${value}`) }))}
              />
              {report.time !== 'Now' && (
                <Selector
                  {...field('time')}
                  label={t('dashboards.time')}
                  description={t('reportResult.longest', { count: report.longestRange })}
                  options={TIMES.map((value) => ({ value, label: t(`dashboards.times.${value}`) }))}
                />
              )}
              {report.time !== 'Now' && values.time === 'Days' && (
                <NumberField {...number('days')} label={t('dashboards.days')} isInteger />
              )}
              {report.time !== 'Now' && values.time === 'Fixed' && (
                <>
                  <DayInput label={t('period.from')} input={field('from')} onEntryErrorChange={fields.watch('from')} />
                  <DayInput label={t('period.to')} input={field('to')} onEntryErrorChange={fields.watch('to')} />
                </>
              )}
              {report.time !== 'Now' && (
                <CheckboxInput
                  label={t('dashboards.compare')}
                  value={values.comparesBefore === YES}
                  onChange={(isOn) => form.set('comparesBefore', isOn ? YES : '')}
                />
              )}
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
              <NumberField {...number('target')} label={t('dashboards.target')} />
              {values.target !== '' && (
                <CheckboxInput
                  label={t('dashboards.isLimit')}
                  value={values.isTargetLimit === YES}
                  onChange={(isOn) => form.set('isTargetLimit', isOn ? YES : '')}
                />
              )}
              <NumberField {...number('refreshMinutes')} label={t('dashboards.refresh')} description={t('dashboards.refreshHelp')} isInteger />
              <Selector
                {...field('size')}
                label={t('dashboards.size')}
                options={SIZES.map((value) => ({ value, label: t(`dashboards.sizes.${value}`) }))}
              />
              <Selector
                {...field('color')}
                label={t('dashboards.tone')}
                description={t('dashboards.toneHelp')}
                options={COLORS.map((value) => ({ value, label: t(`dashboards.color.${value}`) }))}
              />
            </>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
