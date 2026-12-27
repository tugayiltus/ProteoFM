import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { AddDependentDialog } from './AddDependentDialog';
import { LinkDependentDialog } from './LinkDependentDialog';
import { useStatusName } from './useStatusName';
import { STATUS_COLORS, workOrderAddress, workOrderRoot, type WorkOrderDetails } from './workOrders';

type LinkedWork = components['schemas']['LinkedWork'];

/** The other work. Whoever may not open it reads only its number, its state and its team. */
function Entry({ work, timeZone }: { work: LinkedWork; timeZone: string }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { number, status, teamName, details } = work;
  if (!details) {
    return (
      <ListItem
        label={number}
        description={(
          <VStack gap={1}>
            <HStack><Badge variant={STATUS_COLORS[status]} label={statusName(status)} /></HStack>
            {teamName && <Text>{`${t('approvals.team')}: ${teamName}`}</Text>}
          </VStack>
        )}
      />
    );
  }

  const { workOrderId, title, assigneeName, dueAt, isRequired, diagnosis, reason } = details;
  return (
    <ListItem
      label={<Link href={workOrderAddress(workOrderId)}>{`${number} ${title}`}</Link>}
      description={(
        <VStack gap={1}>
          <HStack gap={2} wrap="wrap">
            <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
            <Badge variant={isRequired ? 'warning' : 'neutral'} label={t(isRequired ? 'dependents.required' : 'dependents.optional')} />
          </HStack>
          <Text>{`${t('workOrders.responsible')}: ${assigneeName ?? teamName ?? t('people.nobody')}`}</Text>
          {dueAt && <Text>{`${t('workOrders.due')}: ${dateTimeIn(timeZone, dueAt)}`}</Text>}
          <Text>{`${t('dependents.diagnosis')}: ${diagnosis}`}</Text>
          <Text>{`${t('approvals.reason')}: ${reason}`}</Text>
        </VStack>
      )}
    />
  );
}

/** Work for other teams that this work needs, and the work that needs this one. */
export function DependentWork({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [open, setOpen] = useState<'add' | 'link' | null>(null);
  const { id, timeZone } = workOrder;
  const { data, error } = useQuery({
    queryKey: [...workOrderRoot(orgId), 'dependents', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/dependents', { params: { path: { orgId, id } } })),
  });
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  return (
    <SettingsGroup title={t('dependents.title')} help={t('dependents.help')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.main && (
        <List header={t('dependents.main')} aria-label={t('dependents.main')}><Entry work={data.main} timeZone={timeZone} /></List>
      )}
      {data?.dependents.length === 0 && <Text color="secondary">{t('dependents.none')}</Text>}
      {data && data.dependents.length > 0 && (
        <List hasDividers aria-label={t('dependents.title')}>
          {data.dependents.map((work) => <Entry key={work.number} work={work} timeZone={timeZone} />)}
        </List>
      )}
      {data && (data.canAdd || data.canLink) && (
        <HStack gap={2} wrap="wrap">
          {data.canAdd && <Button label={t('dependents.add')} onClick={() => setOpen('add')} />}
          {data.canLink && <Button label={t('dependents.link')} onClick={() => setOpen('link')} />}
        </HStack>
      )}
      {data && open === 'add' && <AddDependentDialog workOrder={workOrder} version={data.version} onClose={close} />}
      {data && open === 'link' && <LinkDependentDialog workOrder={workOrder} version={data.version} onClose={close} />}
    </SettingsGroup>
  );
}
