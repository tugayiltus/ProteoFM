import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { HOLD_REASONS, readDuration, useRefreshPolicies, writeDuration, type PolicyItem } from './policies';

const INVALID = 400;
const YES = 'yes';
const EVERYWHERE = 'everywhere';

interface Choice {
  value: string;
  label: string;
}

interface Props {
  /** The version that the form starts with, or null for the first one of a site or the organization. */
  source: PolicyItem | null;
  /** What the policy of the source holds for. */
  name: string;
  /** The sites that can still get a policy. */
  sites: Choice[];
  /** The calendars with a published version. */
  calendars: Choice[];
  onClose: () => void;
}

/** Changes a draft, or begins one: the first of a site, or the next version of a published policy. */
export function PolicyDialog({ source, name, sites, calendars, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshPolicies();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(source);
  const isDraft = start !== null && start.publishedAt === null;
  const form = useForm<string>({
    initial: {
      facilityId: start?.facilityId ?? EVERYWHERE,
      calendarSeriesId: start?.calendarSeriesId ?? (calendars.length === 1 ? calendars[0]?.value ?? '' : ''),
      ...Object.fromEntries(PRIORITIES.flatMap((priority) => {
        const target = start?.targets.find((row) => row.priority === priority);
        return [[`response${priority}`, writeDuration(target?.responseMinutes ?? null)], [`resolution${priority}`, writeDuration(target?.resolutionMinutes ?? null)]];
      })),
      ...Object.fromEntries(HOLD_REASONS.map((reason) => [reason, start?.pausingReasons.includes(reason) ? YES : ''])),
    },
    required: ['facilityId', 'calendarSeriesId'],
    // The server speaks of all targets together. Its error stands beside the first one.
    serverNames: { responseNone: 'targets' },
    submit: async (values) => {
      const rows = PRIORITIES.map((priority) => ({
        priority,
        response: readDuration(values[`response${priority}`] ?? ''),
        resolution: readDuration(values[`resolution${priority}`] ?? ''),
      }));
      const wrong = rows.flatMap(({ priority, response, resolution }) => [
        ...(response === undefined ? [[priority === 'None' ? 'targets' : `response${priority}`, ['sla_policy.wrong_duration']]] : []),
        ...(resolution === undefined ? [[`resolution${priority}`, ['sla_policy.wrong_duration']]] : []),
        ...(resolution === null && response ? [[`resolution${priority}`, ['required']]] : []),
        ...(resolution && response && response > resolution ? [[`resolution${priority}`, ['sla_policy.wrong_targets']]] : []),
      ]);
      if (wrong.length > 0) {
        throw new ApiError(INVALID, 'validation.failed', Object.fromEntries(wrong) as Record<string, string[]>);
      }

      const draft = {
        calendarSeriesId: values.calendarSeriesId ?? '',
        targets: rows.flatMap(({ priority, response, resolution }) => (
          resolution ? [{ priority, responseMinutes: response ?? null, resolutionMinutes: resolution }] : []
        )),
        pausingReasons: HOLD_REASONS.filter((reason) => values[reason] === YES),
      };
      const facilityId = values.facilityId === EVERYWHERE ? null : values.facilityId ?? null;
      await (isDraft
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/sla/policies/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...draft } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/sla/policies', { params: { path: { orgId } }, body: { facilityId, ...draft } })));
      await refresh();
      onClose();
    },
  });
  const nextTitle = start ? t('calendars.nextTitle', { name }) : t('policies.add');
  return (
    <EditDialog
      title={isDraft ? t('departments.editTitle', { name }) : nextTitle}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!start && (
            <Selector
              {...form.field('facilityId')}
              label={t('policies.scope')}
              description={t('policies.scopeHelp')}
              options={[{ value: EVERYWHERE, label: t('policies.everywhere') }, ...sites]}
              hasSearch
            />
          )}
          <Selector {...form.field('calendarSeriesId')} label={t('calendars.title')} description={t('policies.calendarHelp')} options={calendars} />
          <Text type="supporting">{t('policies.targetsHelp')}</Text>
          {PRIORITIES.map((priority) => (
            <VStack key={priority} gap={2}>
              <TextInput
                {...form.field(`response${priority}`)}
                label={t('policies.responseOf', { priority: t(`priority.${priority}`) })}
                description={t('policies.durationHelp')}
              />
              <TextInput
                {...form.field(`resolution${priority}`)}
                label={t('policies.resolutionOf', { priority: t(`priority.${priority}`) })}
                description={t('policies.durationHelp')}
              />
            </VStack>
          ))}
          <Text weight="semibold">{t('policies.pauses')}</Text>
          <Text type="supporting">{t('policies.pausesHelp')}</Text>
          {HOLD_REASONS.map((reason) => (
            <CheckboxInput
              key={reason}
              label={t(`holdReason.${reason}`)}
              value={form.values[reason] === YES}
              onChange={(value) => form.set(reason, value ? YES : '')}
            />
          ))}
        </VStack>
      </form>
    </EditDialog>
  );
}
