import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useCalendars } from '../calendars/calendars';
import { useLocationTree } from '../locations/locations';
import { PolicyDialog } from './PolicyDialog';
import { usePolicies, useRefreshPolicies, writeDuration, type PolicyItem } from './policies';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TARGETS_WIDTH = 280;
const ACTIONS_WIDTH = 90;

type Row = PolicyItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'publish' | 'delete'; item: PolicyItem } | null;

/** How fast the organization promises to answer and to finish work. */
export default function PoliciesPage() {
  const { t } = useTranslation();
  const dates = useDates();
  const orgId = useSignedIn().organization.id;
  const { data, error } = usePolicies();
  const { data: calendars, error: calendarError } = useCalendars();
  const { data: locations, error: locationError } = useLocationTree();
  const refresh = useRefreshPolicies();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const onSettled = () => {
    close();
    return refresh();
  };
  const publish = useMutation({
    mutationFn: ({ id, version }: PolicyItem) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/sla/policies/{id}/publish', { params: { path: { orgId, id } }, body: { version } }))
    ),
    onSettled,
  });
  const remove = useMutation({
    mutationFn: ({ id, version }: PolicyItem) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/sla/policies/{id}', { params: { path: { orgId, id }, query: { version } } }))
    ),
    onSettled,
  });
  // The newest version comes first, so that its name is the one that counts.
  const published = (calendars ?? []).filter(({ publishedAt }) => publishedAt !== null).sort((left, right) => right.number - left.number);
  const calendarName = (seriesId: string) => published.find((item) => item.seriesId === seriesId)?.name ?? '…';
  const choices = [...new Set(published.map(({ seriesId }) => seriesId))].map((value) => ({ value, label: calendarName(value) }));
  const sites = (locations ?? []).filter(({ kind }) => kind === 'Facility');
  const nameOf = ({ facilityId }: PolicyItem) => (
    facilityId === null ? t('policies.everywhere') : sites.find(({ id }) => id === facilityId)?.name ?? '…'
  );
  /** A new action takes the message of the last one away. */
  const show = (next: Open) => {
    publish.reset();
    remove.reset();
    setOpen(next);
  };
  const actionsOf = (item: PolicyItem) => {
    const edit = () => show({ what: 'edit', item });
    if (item.publishedAt === null) {
      return [
        { label: t('departments.edit'), onClick: edit },
        { label: t('calendars.publish'), onClick: () => show({ what: 'publish', item }) },
        { label: t('calendars.delete'), onClick: () => show({ what: 'delete', item }) },
      ];
    }

    const isNewest = !data?.some((other) => other.facilityId === item.facilityId && other.number > item.number);
    return isNewest ? [{ label: t('calendars.next'), onClick: edit }] : [];
  };
  const asked = open?.what === 'publish' || open?.what === 'delete' ? open : null;
  const answer = asked?.what === 'publish' ? publish : remove;
  const isReady = data !== undefined && calendars !== undefined && locations !== undefined;
  const problem = error ?? calendarError ?? locationError;
  return (
    <Page
      title={t('policies.title')}
      actions={(
        <Button label={t('policies.add')} variant="primary" isDisabled={!isReady || choices.length === 0} onClick={() => show({ what: 'add' })} />
      )}
    >
      <ProblemBanner error={problem ?? publish.error ?? remove.error} />
      {(publish.isSuccess || remove.isSuccess) && <Done text={t('common.saved')} />}
      {!isReady && !problem && <Spinner label={t('common.loading')} />}
      {isReady && data.length === 0 && (
        <EmptyState title={t('policies.none')} description={t(choices.length === 0 ? 'policies.calendarFirst' : 'policies.noneHelp')} />
      )}
      {isReady && data.length > 0 && (
        <RecordTable<Row>
          aria-label={t('policies.title')}
          data={data}
          idKey="id"
          columns={[
            {
              key: 'scope',
              header: t('policies.scope'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text weight="semibold">{nameOf(item)}</Text>
                  <Text type="supporting">{t('calendars.version', { number: item.number })}</Text>
                  {item.publishedAt === null
                    ? <HStack><Badge label={t('calendars.draft')} /></HStack>
                    : <Text type="supporting">{t('calendars.publishedAt', { date: dates.date(item.publishedAt) })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'targets',
              header: t('policies.targets'),
              width: proportional(3, { minWidth: TARGETS_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  {item.targets.map(({ priority, responseMinutes, resolutionMinutes }) => (
                    <Text key={priority}>
                      {t(responseMinutes === null ? 'policies.targetWithoutResponse' : 'policies.target', {
                        priority: t(`priority.${priority}`), response: writeDuration(responseMinutes), resolution: writeDuration(resolutionMinutes),
                      })}
                    </Text>
                  ))}
                  {item.targets.length === 0 && <Text>{t('policies.noTargets')}</Text>}
                  <Text type="supporting">{calendarName(item.calendarSeriesId)}</Text>
                  {item.pausingReasons.length > 0 && (
                    <Text type="supporting">
                      {t('policies.pausedBy', { reasons: item.pausingReasons.map((reason) => t(`holdReason.${reason}`)).join(', ') })}
                    </Text>
                  )}
                </VStack>
              ),
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => {
                const items = actionsOf(item);
                return items.length > 0 && <MoreMenu label={t('people.actionsFor', { name: `${nameOf(item)} ${item.number}` })} items={items} />;
              },
            },
          ]}
        />
      )}
      {(open?.what === 'add' || open?.what === 'edit') && (
        <PolicyDialog
          source={open.what === 'edit' ? open.item : null}
          name={open.what === 'edit' ? nameOf(open.item) : ''}
          sites={sites.filter(({ isActive }) => isActive).map((item) => namedOption(t, item))}
          calendars={choices}
          onClose={close}
        />
      )}
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={close}
        title={t(asked?.what === 'publish' ? 'calendars.publishTitle' : 'calendars.deleteTitle', { name: asked ? nameOf(asked.item) : '' })}
        description={t(asked?.what === 'publish' ? 'policies.publishQuestion' : 'calendars.deleteQuestion')}
        actionLabel={t(asked?.what === 'publish' ? 'calendars.publish' : 'calendars.delete')}
        actionVariant={asked?.what === 'publish' ? 'primary' : 'destructive'}
        cancelLabel={t('common.cancel')}
        isActionLoading={answer.isPending}
        onAction={() => asked && answer.mutate(asked.item)}
      />
    </Page>
  );
}
