import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { EscalationDialog } from './EscalationDialog';
import { HandoverText } from './Handover';
import { useRefreshRuleSets, useRuleSets, type EscalationRuleSetItem } from './escalations';
import { useRecipientName } from './useRecipientName';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const LEVELS_WIDTH = 280;
const ACTIONS_WIDTH = 90;

type Row = EscalationRuleSetItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'delete'; item: EscalationRuleSetItem } | null;

/** Who is told, and when, while the time for a piece of work runs out. */
export default function EscalationsPage() {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const { data, error } = useRuleSets();
  const { data: locations, error: locationError } = useLocationTree();
  const refresh = useRefreshRuleSets();
  const recipientName = useRecipientName();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const remove = useMutation({
    mutationFn: ({ id, version }: EscalationRuleSetItem) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/escalation-rule-sets/{id}', { params: { path: { orgId, id }, query: { version } } }))
    ),
    onSettled: () => {
      close();
      return refresh();
    },
  });
  // The answer to an earlier delete says nothing about what is opened now.
  const show = (next: Open) => {
    remove.reset();
    setOpen(next);
  };
  const sites = (locations ?? []).filter(({ kind }) => kind === 'Facility');
  const isFree = (facilityId: string | null) => !data?.some((item) => item.facilityId === facilityId);
  const freeSites = sites.filter(({ id, isActive }) => isActive && isFree(id)).map((item) => namedOption(t, item));
  const nameOf = ({ facilityId }: EscalationRuleSetItem) => (
    facilityId === null ? t('policies.everywhere') : sites.find(({ id }) => id === facilityId)?.name ?? '…'
  );
  const asked = open?.what === 'delete' ? open.item : null;
  const isReady = data !== undefined && locations !== undefined;
  const problem = error ?? locationError;
  return (
    <Page
      title={t('escalations.title')}
      actions={(
        <Button
          label={t('escalations.add')}
          variant="primary"
          isDisabled={!isReady || (!isFree(null) && freeSites.length === 0)}
          onClick={() => show({ what: 'add' })}
        />
      )}
    >
      <Text type="supporting">{t('escalations.help')}</Text>
      <ProblemBanner error={problem ?? remove.error} />
      {!isReady && !problem && <Spinner label={t('common.loading')} />}
      {isReady && data.length === 0 && <EmptyState title={t('escalations.none')} description={t('escalations.noneHelp')} />}
      {isReady && data.length > 0 && (
        <RecordTable<Row>
          aria-label={t('escalations.title')}
          data={data}
          idKey="id"
          columns={[
            {
              key: 'scope',
              header: t('policies.scope'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => <Text weight="semibold">{nameOf(item)}</Text>,
            },
            {
              key: 'levels',
              header: t('escalations.levels'),
              width: proportional(3, { minWidth: LEVELS_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  {item.levels.map(({ percent, recipients, handover }, index) => (
                    <VStack key={percent} gap={0}>
                      <Text>
                        {t('escalations.summary', { number: index + 1, percent, recipients: recipients.map(recipientName).join(', ') })}
                      </Text>
                      {handover && <HandoverText number={index + 1} target={handover} />}
                    </VStack>
                  ))}
                </VStack>
              ),
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => (
                <MoreMenu
                  label={t('people.actionsFor', { name: nameOf(item) })}
                  items={[
                    { label: t('departments.edit'), onClick: () => show({ what: 'edit', item }) },
                    { label: t('calendars.delete'), onClick: () => show({ what: 'delete', item }) },
                  ]}
                />
              ),
            },
          ]}
        />
      )}
      {(open?.what === 'add' || open?.what === 'edit') && (
        <EscalationDialog
          source={open.what === 'edit' ? open.item : null}
          name={open.what === 'edit' ? nameOf(open.item) : ''}
          isEverywhereFree={isFree(null)}
          sites={freeSites}
          onClose={close}
        />
      )}
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={close}
        title={t('escalations.deleteTitle', { name: asked ? nameOf(asked) : '' })}
        description={t('escalations.deleteQuestion')}
        actionLabel={t('calendars.delete')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={remove.isPending}
        onAction={() => asked && remove.mutate(asked)}
      />
    </Page>
  );
}
