import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { SupportDecisionDialog } from './SupportDecisionDialog';
import { SupportDialog } from './SupportDialog';
import { canAskForSupport, SUPPORT_COLORS, useSupportRequests, type SupportRequestItem } from './support';
import type { WorkOrderDetails } from './workOrders';

type Open = { what: 'ask' } | { what: 'approve' | 'refuse'; request: SupportRequestItem };

/** The requests for support or for a handover, with what was tried, what is needed and what became of them. */
export function SupportRequests({ workOrder, headingRef }: {
  workOrder: WorkOrderDetails;
  /** Gets the focus from the notice at the top of the page. */
  headingRef?: Ref<HTMLHeadingElement>;
}) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const { data, error } = useSupportRequests(workOrder.id);
  const [open, setOpen] = useState<Open | null>(null);
  useFocusAfter(open !== null);
  const close = () => setOpen(null);
  const { facilityId, timeZone } = workOrder;
  const canDecide = isAllowedIn(account, 'ManageWorkOrders', facilityId);
  const canAsk = canAskForSupport(workOrder) && data?.every(({ state }) => state !== 'Waiting') === true;
  // An open dialog stays when the work changes behind it, because it explains why it was refused.
  if (!error && !open && !canAsk && !data?.length) {
    return null;
  }

  const at = (name: string | null, time: string) => t('support.byAt', { name: name ?? t('workPage.formerMember'), time: dateTimeIn(timeZone, time) });
  return (
    <SettingsGroup title={t('support.title')} help={t('support.help')} {...(headingRef && { headingRef })}>
      <ProblemBanner error={error} />
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('support.title')}>
          {data.map((request) => {
            const { id, kind, state, personName, attempted, need, createdAt, decidedAt, decidedByName, decisionNote, toName } = request;
            return (
              <ListItem
                key={id}
                label={t(`support.kinds.${kind}`)}
                description={(
                  <VStack gap={1}>
                    <HStack><Badge variant={SUPPORT_COLORS[state]} label={t(`support.states.${state}`)} /></HStack>
                    <Text color="secondary">{at(personName, createdAt)}</Text>
                    <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{`${t('support.attempted')}: ${attempted}`}</Text>
                    <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{`${t('support.need')}: ${need}`}</Text>
                    {decidedAt && <Text color="secondary">{t('support.decided', { by: at(decidedByName, decidedAt) })}</Text>}
                    {toName && <Text>{t('support.givenTo', { name: toName })}</Text>}
                    {decisionNote && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{`${t('support.note')}: ${decisionNote}`}</Text>}
                    {canDecide && state === 'Waiting' && (
                      <HStack gap={2} wrap="wrap">
                        <Button variant="primary" label={t('support.approve')} onClick={() => setOpen({ what: 'approve', request })} />
                        <Button label={t('support.refuse')} onClick={() => setOpen({ what: 'refuse', request })} />
                      </HStack>
                    )}
                  </VStack>
                )}
              />
            );
          })}
        </List>
      )}
      {canAsk && <HStack><Button label={t('support.ask')} onClick={() => setOpen({ what: 'ask' })} /></HStack>}
      {open?.what === 'ask' && <SupportDialog workOrder={workOrder} onClose={close} />}
      {open && open.what !== 'ask' && (
        <SupportDecisionDialog workOrder={workOrder} request={open.request} decision={open.what} onClose={close} />
      )}
    </SettingsGroup>
  );
}
